using System.Collections.ObjectModel;
using System.Globalization;
using AzMud.App.Mapping;
using AzMud.Core.Text;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Services;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// What the configuration wizard needs from the session (set by the map panel; tests supply their own): the live capture,
/// the log file, the text parser and the session's colours.
/// </summary>
public sealed class MapperConfigWizardHost
{
    /// <summary>The session is connected (the wizard can send its move).</summary>
    public Func<bool> IsConnected { get; init; } = () => false;

    /// <summary>Sends the move and captures the room (<see cref="MapperConfigCapture"/>); null without a session.</summary>
    public Func<string, TimeSpan, Task<MapperCaptureResult>>? Capture { get; init; }

    /// <summary>Asks for a log file to read (null = cancelled); null: no file picker.</summary>
    public Func<Task<string?>>? PickLogFile { get; init; }

    /// <summary>Reads a log file into coloured lines (text, ANSI or HTML logs).</summary>
    public Func<string, IReadOnlyList<StyledLine>>? ReadLog { get; init; }

    /// <summary>Reads pasted or edited text into lines (ANSI escape codes become colours).</summary>
    public Func<string, IReadOnlyList<StyledLine>>? ParseText { get; init; }

    /// <summary>A room-name colour setting as a colour (the session's palette).</summary>
    public Func<string, RgbColor?>? ResolveColor { get; init; }

    /// <summary>A colour as a cMUD colour name (<c>bold yellow</c>) when the palette has it, else null (then <c>#RRGGBB</c>).</summary>
    public Func<RgbColor, string?>? ColorName { get; init; }

    /// <summary>The map's directions (the exit words).</summary>
    public DirectionTable? Directions { get; init; }

    /// <summary>The move sent last time (cMUD's default: south).</summary>
    public string? LastCommand { get; init; }

    /// <summary>The session receives GMCP room data (cMUD then turns on Use vNum to match rooms).</summary>
    public bool GmcpRooms { get; init; }

    /// <summary>Where the session takes room data from (the text settings apply only to text capture).</summary>
    public RoomCaptureMethod CaptureMethod { get; init; }

    /// <summary>The last GMCP room (Room.Info) the session received on this connection, or null.</summary>
    public Func<AzMud.Mapper.Tracking.RoomObservation?>? LastGmcpRoom { get; init; }

    /// <summary>The session's speedwalk run command (Preferences › Scripting › General Scripting › Speedwalk run command), or null.</summary>
    public string? RunCommand { get; init; }
}

/// <summary>A line of the wizard's room text, with the part of the room it is (highlighted as cMUD's wizard does).</summary>
public sealed partial class ConfigLineViewModel : ObservableObject
{
    public ConfigLineViewModel(int index, ConfigLine line, ConfigLineRole role)
    {
        Index = index;
        Line = line;
        Role = role;
        Foreground = line.Color is { } c ? new ImmutableSolidColorBrush(Color.FromRgb(c.R, c.G, c.B)) : null;
    }

    public int Index { get; }

    public ConfigLine Line { get; }

    /// <summary>The text as shown (a blank line as a space, so the row keeps its height).</summary>
    public string Text => Line.Text.Length == 0 ? " " : Line.Text;

    /// <summary>The line's colour from the MUD (null: the default colour).</summary>
    public IBrush? Foreground { get; }

    /// <summary>The line has a colour of its own (else it is shown in the output's colour).</summary>
    public bool HasColor => Foreground is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RoleText), nameof(IsName), nameof(IsDescription), nameof(IsExits), nameof(IsPrompt), nameof(IsRoomPart))]
    public partial ConfigLineRole Role { get; set; }

    public string RoleText => Role switch
    {
        ConfigLineRole.Name => "Name",
        ConfigLineRole.Description => "Desc",
        ConfigLineRole.Exits => "Exits",
        ConfigLineRole.Prompt => "Prompt",
        _ => "",
    };

    public bool IsName => Role == ConfigLineRole.Name;
    public bool IsDescription => Role == ConfigLineRole.Description;
    public bool IsExits => Role == ConfigLineRole.Exits;
    public bool IsPrompt => Role == ConfigLineRole.Prompt;
    public bool IsRoomPart => Role != ConfigLineRole.None;

    public string Tip => (Line.IsPrompt ? "Arrived as a prompt (telnet GA/EOR). " : "") +
                         (Line.Color is { } c ? $"Colour #{c.R:X2}{c.G:X2}{c.B:X2}." : "Default colour.");
}

/// <summary>A setting the wizard changes: cMUD's label, the value before and after.</summary>
public sealed record ConfigSettingChange(string Label, string Before, string After);

/// <summary>
/// cMUD's mapper configuration wizard (help: "Automatic Mapper Configuration", topic 2772, and "Mapper Wizard Offline",
/// 2773), opened by the map's Config › New Configuration and Reconfigure. Three steps:
/// <list type="number">
/// <item><b>Room text</b>: Send and Capture sends the move typed (cMUD's default <c>south</c>) once and captures what the
/// MUD shows until the prompt; or, offline, the text is pasted into the box or read from a log file (cMUD's Offline
/// Setup). The captured text can be edited. What to detect: the room name and the description (the exits always).</item>
/// <item><b>Mark the room</b>: the lines, with the proposed name, description, exits and prompt highlighted
/// (<see cref="MapperConfigurator.Propose"/>); a line is marked as another part with the buttons.</item>
/// <item><b>Settings</b>: the settings the marking gives (<see cref="MapperConfigurator.Derive"/>), what changes, and
/// whether the mapper then finds the marked room in the text (<see cref="MapperConfigurator.Check"/>).</item>
/// </list>
/// Finish hands back <see cref="Result"/> (the map panel stores it in the session); Cancel changes nothing. Reconfigure
/// starts from the session's settings and proposes what they find; New Configuration starts from the default text
/// capture settings (the failure messages, walking and colours are kept).
/// </summary>
public sealed partial class MapperConfigWizardViewModel : ViewModelBase
{
    /// <summary>The wizard's steps.</summary>
    public const int TextStep = 0, MarkStep = 1, SettingsStep = 2;

    /// <summary>The most lines read from a log file (its last lines).</summary>
    public const int MaxLogLines = 300;

    private readonly MapperSettings _current;
    private readonly MapperConfigWizardHost _host;
    private IReadOnlyList<ConfigLine>? _source;
    private string? _sourceText;
    private IReadOnlyList<ConfigLine> _lines = [];
    private string? _markedText;
    private MapperSettings? _derived;

    public MapperConfigWizardViewModel(MapperSettings current, bool reconfigure, MapperConfigWizardHost? host = null)
    {
        _current = current.Clone();
        _host = host ?? new MapperConfigWizardHost();
        IsReconfigure = reconfigure;
        MoveCommand = _host.LastCommand is { Length: > 0 } last ? last : "south";
        RunCommand = _host.RunCommand ?? "";
        Method = _host.CaptureMethod;
        DetectName = !reconfigure || current.CaptureName;
        DetectDescription = !reconfigure || current.CaptureDescription;
    }

    public bool IsReconfigure { get; }

    public string Title => IsReconfigure ? "Reconfigure Mapper" : "New Mapper Configuration";

    /// <summary>Raised when the wizard is finished (true) or cancelled (false); the view closes the window.</summary>
    public event Action<bool>? CloseRequested;

    /// <summary>Finished: <see cref="Result"/> is the new configuration.</summary>
    public bool Accepted { get; private set; }

    /// <summary>The settings to store (set by Finish).</summary>
    public MapperSettings? Result { get; private set; }

    /// <summary>The move command used for the capture (stored with the session on Finish).</summary>
    public string? UsedCommand { get; private set; }

    /// <summary>
    /// Optional: the MUD's own speedwalk command (Aardwolf's <c>run</c>), used by <c>#RUN</c>: the path goes as one command
    /// (<c>run 2n6e</c>) instead of a line per step. Stored with the session on Finish.
    /// </summary>
    [ObservableProperty] public partial string RunCommand { get; set; }

    // ------------------------------------------------------------------ steps

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTextStep), nameof(IsMarkStep), nameof(IsSettingsStep), nameof(StepText), nameof(CanGoBack), nameof(IsLastStep))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand), nameof(FinishCommand))]
    public partial int Step { get; set; }

    public bool IsTextStep => Step == TextStep;
    public bool IsMarkStep => Step == MarkStep;
    public bool IsSettingsStep => Step == SettingsStep;
    public bool IsLastStep => Step == SettingsStep;
    public bool CanGoBack => Step > TextStep;

    public string StepText => Step switch
    {
        TextStep => "Step 1 of 3 · Room text",
        MarkStep => "Step 2 of 3 · Mark the room",
        _ => "Step 3 of 3 · Settings",
    };

    /// <summary>Why the step cannot go on (no text, no exit line), or null.</summary>
    [ObservableProperty] public partial string? Error { get; set; }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        Error = null;
        if (Step == SettingsStep && !UsesText) Step = TextStep; // no text was marked
        else if (Step > TextStep) Step--;
    }

    /// <summary>Where the mapper takes rooms from (Map Preferences › Configuration › Room data from).</summary>
    public static IReadOnlyList<RoomCaptureMethod> Methods { get; } =
        [RoomCaptureMethod.Auto, RoomCaptureMethod.Gmcp, RoomCaptureMethod.Mxp, RoomCaptureMethod.Text, RoomCaptureMethod.Scripts];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesText), nameof(MethodNote), nameof(HasMethodNote), nameof(MethodHelp))]
    public partial RoomCaptureMethod Method { get; set; }

    /// <summary>The room text is read (Auto, Text): the text steps apply.</summary>
    public bool UsesText => Method is RoomCaptureMethod.Auto or RoomCaptureMethod.Text;

    public string MethodHelp => Method switch
    {
        RoomCaptureMethod.Auto => "GMCP Room.Info when the MUD sends it, else MXP room tags, else the room text configured below.",
        RoomCaptureMethod.Gmcp => "GMCP Room.Info only: rooms by their number, name, area and exits. Nothing to mark: Next shows the settings.",
        RoomCaptureMethod.Mxp => "MXP room tags only (RName, RDesc, RExits, RNum). Nothing to mark: Next shows the settings.",
        RoomCaptureMethod.Text => "The room text only, as configured below (cMUD's mapper configuration).",
        _ => "Only what scripts tag with #TAG (and #OK). Nothing to mark: Next shows the settings.",
    };

    /// <summary>The last GMCP room the session received, described; null when there is none.</summary>
    public string? GmcpRoomText => _host.LastGmcpRoom?.Invoke() is { } room
        ? $"GMCP Room.Info: {Describe(room)}{(room.Vnum is { } n ? $", room number {n}" : "")}{(room.Zone is { Length: > 0 } z ? $", area {z}" : "")}."
        : _host.GmcpRooms ? "The MUD sends GMCP room data." : null;

    public bool HasGmcpRoomText => GmcpRoomText is not null;

    private bool CanNext() => Step switch
    {
        TextStep => !IsCapturing,
        MarkStep => Lines.Any(l => l.IsExits),
        _ => false,
    };

    [RelayCommand(CanExecute = nameof(CanNext))]
    private void Next()
    {
        Error = null;
        if (Step == TextStep && !UsesText) GoToSettingsWithoutText();
        else if (Step == TextStep) GoToMarking();
        else if (Step == MarkStep) GoToSettings();
    }

    [RelayCommand(CanExecute = nameof(IsLastStep))]
    private void Finish()
    {
        if (_derived is null) return;
        Result = _derived.Clone();
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel()
    {
        Accepted = false;
        Result = null;
        CloseRequested?.Invoke(false);
    }

    // ------------------------------------------------------------------ step 1: the room text

    /// <summary>The command that moves you out of the room (cMUD's default: south).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendAndCaptureCommand))]
    public partial string MoveCommand { get; set; }

    /// <summary>How long to wait for the prompt (cMUD's delay: raise it on a slow MUD).</summary>
    [ObservableProperty] public partial int WaitSeconds { get; set; } = 5;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendAndCaptureCommand), nameof(NextCommand), nameof(LoadLogFileCommand))]
    public partial bool IsCapturing { get; set; }

    /// <summary>What the last capture or log file gave.</summary>
    [ObservableProperty] public partial string? CaptureStatus { get; set; }

    /// <summary>The room text: the capture, a log file's last lines, or text pasted in (offline). Editable.</summary>
    [ObservableProperty] public partial string Text { get; set; } = "";

    /// <summary>Detect the room name (off: the MUD shows no room names).</summary>
    [ObservableProperty] public partial bool DetectName { get; set; }

    /// <summary>Detect the description (off: the MUD is in brief mode).</summary>
    [ObservableProperty] public partial bool DetectDescription { get; set; }

    public bool IsConnected => _host.IsConnected();

    /// <summary>cMUD's offline mode: the text pasted or read from a log instead of captured.</summary>
    public string OfflineHint => IsConnected
        ? "Or offline: paste the MUD's text into the box below, or load a log file."
        : "Not connected: paste the MUD's text into the box below, or load a log file (offline mode).";

    public bool CanLoadLogFile => _host.PickLogFile is not null && _host.ReadLog is not null;

    /// <summary>The session takes its rooms from somewhere other than the text: these settings apply to text capture only.</summary>
    public string? MethodNote => Method switch
    {
        RoomCaptureMethod.Auto when _host.GmcpRooms => "The MUD sends GMCP room data, which the mapper uses in place of the text: these settings are for when it does not.",
        _ => null,
    };

    public bool HasMethodNote => MethodNote is not null;

    private bool CanSend() => !IsCapturing && MoveCommand.Trim().Length > 0 && _host.Capture is not null && _host.IsConnected();

    /// <summary>
    /// Send and Capture: sends <see cref="MoveCommand"/> to the MUD once and puts what the MUD shows, up to the prompt, in
    /// the text box. Only this button sends anything; each press sends one command.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAndCaptureAsync()
    {
        if (_host.Capture is not { } capture) return;
        IsCapturing = true;
        Error = null;
        var command = MoveCommand.Trim();
        CaptureStatus = $"Sent “{command}”: waiting for the MUD…";
        try
        {
            var result = await capture(command, TimeSpan.FromSeconds(Math.Clamp(WaitSeconds, 1, 60)));
            if (result.Error is { } error)
            {
                CaptureStatus = error;
                return;
            }
            UsedCommand = command;
            SetSource(result.Lines);
            var count = result.Lines.Count(l => !l.IsBlank);
            CaptureStatus = result.EndedByPrompt
                ? $"Sent “{command}”: captured {count} lines, up to the prompt."
                : count == 0
                    ? $"Sent “{command}”: nothing arrived within {WaitSeconds} s. Raise the wait on a slow MUD, or paste the text."
                    : $"Sent “{command}”: captured {count} lines; no prompt arrived within {WaitSeconds} s.";
        }
        finally
        {
            IsCapturing = false;
            SendAndCaptureCommand.NotifyCanExecuteChanged();
        }
        OnPropertyChanged(nameof(GmcpRoomText));
        OnPropertyChanged(nameof(HasGmcpRoomText));
    }

    /// <summary>Log File (cMUD's offline mode): reads a log's last lines into the text box, with their colours.</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadLogFileAsync()
    {
        if (_host.PickLogFile is not { } pick || _host.ReadLog is not { } read) return;
        var path = await pick();
        if (path is null) return;
        IReadOnlyList<StyledLine> lines;
        try
        {
            lines = read(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CaptureStatus = "The log could not be read: " + ex.Message;
            return;
        }
        var kept = lines.Count > MaxLogLines ? lines.Skip(lines.Count - MaxLogLines).ToList() : lines;
        SetSource(kept.Select(l => ConfigLine.From(l)).ToList());
        CaptureStatus = lines.Count > MaxLogLines
            ? $"Read the last {MaxLogLines} of {lines.Count} lines of {Path.GetFileName(path)}."
            : $"Read {lines.Count} lines from {Path.GetFileName(path)}.";
    }

    private bool CanLoad() => !IsCapturing && CanLoadLogFile;

    private bool _settingText;

    private void SetSource(IReadOnlyList<ConfigLine> lines)
    {
        _source = lines;
        _sourceText = string.Join("\n", lines.Select(l => l.Text));
        _settingText = true;
        try
        {
            Text = _sourceText;
        }
        finally
        {
            _settingText = false;
        }
    }

    /// <summary>Text pasted with ANSI escape codes (a raw log): read into lines with their colours, the codes left out of the box.</summary>
    partial void OnTextChanged(string value)
    {
        if (_settingText || !value.Contains('\u001b') || _host.ParseText is not { } parse) return;
        SetSource(parse(value.Replace("\r\n", "\n", StringComparison.Ordinal)).Select(l => ConfigLine.From(l)).ToList());
        CaptureStatus = "The pasted text's colours are kept (its escape codes are not shown).";
    }

    /// <summary>The text as lines: the capture or log (with colours and prompts) while the box is unchanged, else the box's text.</summary>
    public IReadOnlyList<ConfigLine> CurrentLines()
    {
        var text = Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (_source is not null && text == _sourceText) return _source;
        if (text.Trim().Length == 0) return [];
        if (_host.ParseText is { } parse) return parse(text).Select(l => ConfigLine.From(l)).ToList();
        return text.Split('\n').Select(l => new ConfigLine(l.TrimEnd('\r'))).ToList();
    }

    // ------------------------------------------------------------------ step 2: marking the room

    /// <summary>The lines with their parts.</summary>
    public ObservableCollection<ConfigLineViewModel> Lines { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MarkCommand))]
    public partial ConfigLineViewModel? SelectedLine { get; set; }

    /// <summary>What is marked: the name, the description's lines, the exits and the prompt.</summary>
    public string MarkSummary
    {
        get
        {
            var name = Lines.FirstOrDefault(l => l.IsName)?.Line.Text.Trim();
            var desc = Lines.Count(l => l.IsDescription);
            var exits = Lines.FirstOrDefault(l => l.IsExits)?.Line.Text.Trim();
            var prompt = Lines.FirstOrDefault(l => l.IsPrompt)?.Line.Text.Trim();
            return $"Name: {name ?? "none"} · Description: {(desc == 0 ? "none" : desc == 1 ? "1 line" : $"{desc} lines")} · " +
                   $"Exits: {exits ?? "none (mark the exit line)"} · Prompt: {prompt ?? "none"}";
        }
    }

    private void GoToMarking()
    {
        var lines = CurrentLines();
        if (lines.All(l => l.IsBlank))
        {
            Error = "There is no room text: send a move to capture one from the MUD, paste the MUD's text, or load a log file.";
            return;
        }
        // Back and Next again keep the marks, unless the text or what to detect changed.
        var text = $"{DetectName}{DetectDescription}\n" + string.Join("\n", lines.Select(l => l.Text));
        if (text != _markedText || Lines.Count == 0)
        {
            _lines = lines;
            _markedText = text;
            Propose();
        }
        Step = MarkStep;
    }

    /// <summary>Propose Again: the automatic proposal (Reconfigure: what the session's settings find, if anything).</summary>
    [RelayCommand]
    private void Propose()
    {
        var roles = MapperConfigurator.Propose(_lines, IsReconfigure ? _current : null, DetectName, DetectDescription, _host.Directions, _host.ResolveColor);
        foreach (var line in Lines) line.PropertyChanged -= OnLineChanged;
        Lines.Clear();
        for (var i = 0; i < _lines.Count; i++)
        {
            var line = new ConfigLineViewModel(i, _lines[i], roles[i]);
            line.PropertyChanged += OnLineChanged;
            Lines.Add(line);
        }
        SelectedLine = Lines.FirstOrDefault(l => l.IsName) ?? Lines.FirstOrDefault(l => l.IsExits);
        OnMarkingChanged();
    }

    private void OnLineChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConfigLineViewModel.Role)) OnMarkingChanged();
    }

    private void OnMarkingChanged()
    {
        OnPropertyChanged(nameof(MarkSummary));
        NextCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Marks the selected line as <paramref name="role"/> (<c>Name</c>, <c>Description</c>, <c>Exits</c>, <c>Prompt</c>,
    /// <c>None</c>). The room has one name, one exit line and one prompt: marking another moves the mark.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Mark(string? role)
    {
        if (SelectedLine is not { } line || !Enum.TryParse<ConfigLineRole>(role, true, out var r)) return;
        MarkLine(line.Index, r);
    }

    private bool HasSelection(string? role) => SelectedLine is not null;

    /// <summary>Marks line <paramref name="index"/> (for tests and the view).</summary>
    public void MarkLine(int index, ConfigLineRole role)
    {
        if (index < 0 || index >= Lines.Count) return;
        if (role is ConfigLineRole.Name or ConfigLineRole.Exits or ConfigLineRole.Prompt)
            foreach (var other in Lines.Where(l => l.Role == role && l.Index != index)) other.Role = ConfigLineRole.None;
        Lines[index].Role = role;
    }

    /// <summary>The marking as roles, one per line.</summary>
    public IReadOnlyList<ConfigLineRole> Roles => Lines.Select(l => l.Role).ToList();

    // ------------------------------------------------------------------ step 3: the settings

    /// <summary>The settings the wizard changes (cMUD's labels, before and after).</summary>
    public ObservableCollection<ConfigSettingChange> Changes { get; } = [];

    public bool HasNoChanges => Changes.Count == 0;

    /// <summary>What the mapper finds in the text with the new settings.</summary>
    [ObservableProperty] public partial string CheckText { get; set; } = "";

    /// <summary>The mapper finds the marked room with the new settings.</summary>
    [ObservableProperty] public partial bool CheckOk { get; set; }

    /// <summary>The derived settings (null before step 3).</summary>
    public MapperSettings? Derived => _derived;

    private void GoToSettings()
    {
        var baseline = IsReconfigure ? _current : _current.WithDefaultTextCapture();
        var roles = Roles;
        var derived = MapperConfigurator.Derive(_lines, roles, baseline, _host.ColorName, _host.Directions, _host.ResolveColor);
        derived.CaptureMethod = Method;
        // cMUD: Use vNum to match rooms is "Enabled by default when doing a Config on a MUD using GMCP".
        if (_host.GmcpRooms) derived.UseVnumMatching = true;
        _derived = derived;
        Changes.Clear();
        foreach (var change in Compare(_current, derived)) Changes.Add(change);
        OnPropertyChanged(nameof(HasNoChanges));
        var check = MapperConfigurator.Check(_lines, roles, derived, _host.ResolveColor);
        CheckOk = check.IsOk;
        CheckText = check.IsOk
            ? $"With these settings the mapper finds the room: {Describe(check.Room!)}."
            : string.Join(" ", check.Problems) + (check.Room is { } room ? $" (It finds: {Describe(room)}.)" : "") +
              " Go back to mark the lines again, or finish and adjust the settings in Map Preferences › Configuration.";
        Step = SettingsStep;
    }

    /// <summary>GMCP, MXP or scripts: no text to mark; the settings are the current ones with the new source.</summary>
    private void GoToSettingsWithoutText()
    {
        var derived = _current.Clone();
        derived.CaptureMethod = Method;
        // cMUD: Use vNum to match rooms is "Enabled by default when doing a Config on a MUD using GMCP".
        if (Method == RoomCaptureMethod.Gmcp || _host.GmcpRooms) derived.UseVnumMatching = true;
        _derived = derived;
        Changes.Clear();
        foreach (var change in Compare(_current, derived)) Changes.Add(change);
        OnPropertyChanged(nameof(HasNoChanges));
        CheckOk = Method != RoomCaptureMethod.Gmcp || _host.GmcpRooms;
        CheckText = Method switch
        {
            RoomCaptureMethod.Gmcp when _host.GmcpRooms => "The MUD sends GMCP room data: the mapper follows it." + (GmcpRoomText is { } t && _host.LastGmcpRoom?.Invoke() is not null ? " " + t : ""),
            RoomCaptureMethod.Gmcp => "No GMCP room data has arrived on this connection yet: the mapper finds no rooms until the MUD sends Room.Info.",
            RoomCaptureMethod.Mxp => "The mapper reads the MXP room tags the MUD sends.",
            _ => "The mapper takes rooms only from scripts (#TAG).",
        };
        Step = SettingsStep;
    }

    private static string Describe(AzMud.Mapper.Tracking.RoomObservation room)
    {
        var lines = (room.Description ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        var exits = room.Exits is { Count: > 0 } e ? string.Join(", ", e.Select(x => x.Direction)) : "none";
        return $"“{room.Name ?? "(no name)"}”, {(lines == 1 ? "1 description line" : $"{lines} description lines")}, exits {exits}";
    }

    /// <summary>The settings that differ, with cMUD's labels (Map Preferences › Configuration).</summary>
    public static IEnumerable<ConfigSettingChange> Compare(MapperSettings before, MapperSettings after)
    {
        static string YesNo(bool b) => b ? "on" : "off";
        static string Text(string s, string empty) => s.Trim().Length == 0 ? empty : s;
        (string Label, Func<MapperSettings, string> Get)[] rows =
        [
            ("Room data from", s => s.CaptureMethod.ToString()),
            ("Room Name", s => YesNo(s.CaptureName)),
            ("Room name colour", s => Text(s.NameColor, "any colour")),
            ("Name Start Line", s => s.NameLine.ToString(CultureInfo.InvariantCulture)),
            ("Room name pattern", s => Text(s.NamePattern, "none")),
            ("Parse vNum in Name", s => Text(s.VnumPattern, "none")),
            ("Name ends with period", s => YesNo(s.NameEndsWithPeriod)),
            ("Room Name uses Proper-case", s => YesNo(s.NameProperCase)),
            ("Room Description", s => YesNo(s.CaptureDescription)),
            ("Exit line keyword (a pattern)", s => s.ExitPattern == AzMud.Mapper.Tracking.TextCaptureOptions.DefaultExitPattern ? "the standard pattern (exits:, obvious exits:, [Exits: …])" : s.ExitPattern),
            ("Exits come before the description", s => YesNo(s.ExitsBeforeDescription)),
            ("A blank line ends the room", s => YesNo(s.BlankLineEndsParagraph)),
            ("Auto Prompt detect", s => YesNo(s.AutoPromptDetect)),
            ("Prompt char", s => Text(s.PromptChar, "none")),
            ("Prompt trigger pattern", s => Text(s.PromptPattern, "none")),
            ("Use vNum to match rooms", s => YesNo(s.UseVnumMatching)),
        ];
        foreach (var (label, get) in rows)
        {
            var (b, a) = (get(before), get(after));
            if (b != a) yield return new ConfigSettingChange(label, b, a);
        }
    }
}
