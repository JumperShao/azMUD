using System.Collections.ObjectModel;
using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>What a debugger message is about (cMUD's Script Debugger categories).</summary>
public enum DebugKind
{
    /// <summary>A #DEBUG message.</summary>
    Message,
    /// <summary>A #WATCH value change.</summary>
    Watch,
    /// <summary>A script error (zScript or Lua).</summary>
    Error,
    /// <summary>A trigger fired.</summary>
    Trigger,
    /// <summary>A line received from the MUD ("Show session text").</summary>
    Text,
    /// <summary>A separator bar (#DEBUG -, a new command line).</summary>
    Separator,
    /// <summary>A script started or a #THREAD was created ("Show thread start").</summary>
    ThreadStart,
    /// <summary>A script or thread ended, was stopped, suspended or started waiting ("Show thread end").</summary>
    ThreadEnd,
    /// <summary>A waiting or suspended thread went on ("Show thread resume").</summary>
    ThreadResume,
    /// <summary>A trigger changed or gagged the line ("Show output line changes").</summary>
    LineChange,
    /// <summary>The ANSI codes of a line from the MUD ("Show ANSI codes").</summary>
    Ansi,
    /// <summary>Bytes received from or sent to the MUD, and telnet negotiation ("Show raw session input/output").</summary>
    Raw,
    /// <summary>A command sent to the MUD ("Show text sent to session").</summary>
    Sent,
    /// <summary>A variable (or another setting) changed ("Show variable change").</summary>
    Variable,
    /// <summary>A script was compiled ("Show when settings compile").</summary>
    Compile,
}

/// <summary>One line of the script debugger.</summary>
/// <param name="Class">The class the message comes from (a trigger's, a variable's, a script's), for the class filter.</param>
/// <param name="Setting">The setting a trigger entry came from, so double-clicking it opens the package editor.</param>
public sealed record DebugEntry(DateTime Time, DebugKind Kind, string Text, ClassFolder? Class = null, SettingItem? Setting = null)
{
    public string TimeText => Time.ToString("HH:mm:ss.fff");

    public string KindText => Kind switch
    {
        DebugKind.Message => "debug",
        DebugKind.Watch => "watch",
        DebugKind.Error => "error",
        DebugKind.Trigger => "trigger",
        DebugKind.Text => "text",
        DebugKind.ThreadStart => "start",
        DebugKind.ThreadEnd => "end",
        DebugKind.ThreadResume => "resume",
        DebugKind.LineChange => "line",
        DebugKind.Ansi => "ansi",
        DebugKind.Raw => "raw",
        DebugKind.Sent => "sent",
        DebugKind.Variable => "var",
        DebugKind.Compile => "compile",
        _ => "",
    };

    public bool IsSeparator => Kind == DebugKind.Separator;

    public bool IsError => Kind == DebugKind.Error;

    /// <summary>Thread messages (drawn in their own colour).</summary>
    public bool IsThread => Kind is DebugKind.ThreadStart or DebugKind.ThreadEnd or DebugKind.ThreadResume;

    /// <summary>Connection data: raw bytes, sent text, ANSI codes.</summary>
    public bool IsData => Kind is DebugKind.Raw or DebugKind.Sent or DebugKind.Ansi;
}

/// <summary>One category of the debugger's Show list: its caption, what cMUD's help says about it, and whether it is shown.</summary>
public sealed partial class DebugCategoryViewModel(DebugKind kind, string caption, string description, bool show, bool needsEnabled)
    : ObservableObject
{
    public DebugKind Kind { get; } = kind;
    public string Caption { get; } = caption;
    public string Description { get; } = description;

    /// <summary>Recorded only while the debugger is enabled (the always-kept ones are #DEBUG, #WATCH and errors).</summary>
    public bool NeedsEnabled { get; } = needsEnabled;

    [ObservableProperty] public partial bool IsShown { get; set; } = show;
}

/// <summary>A class of the debugger's class tree: unchecked, its messages (and its sub-classes') are hidden.</summary>
public sealed partial class DebugClassNode(ClassFolder folder) : ObservableObject
{
    public ClassFolder Folder { get; } = folder;

    public string Name => Folder.Name.Length > 0 ? Folder.Name : "(unnamed class)";

    public ObservableCollection<DebugClassNode> Children { get; } = [];

    [ObservableProperty] public partial bool IsChecked { get; set; } = true;

    [ObservableProperty] public partial bool IsExpanded { get; set; } = true;
}

/// <summary>
/// cMUD's Script Debugger for one session (#DEBUG, Window › Script Debugger): #DEBUG messages, #WATCH values and script
/// errors are always recorded; while <see cref="IsEnabled"/> it also records the categories of cMUD's list that are
/// shown (<see cref="Categories"/>): session text, thread start, end and resume, triggers with their captures, output
/// line changes, ANSI codes, raw input and output (with the telnet negotiation), text sent, variable changes and
/// compiles. The class tree hides the messages of classes that are unchecked, and the search box shows only the
/// entries containing its text. Clear, Add Separator and Save as in cMUD (a separator is also added for every command
/// line entered while it is enabled).
/// </summary>
public sealed partial class DebuggerViewModel : ViewModelBase, IDisposable
{
    /// <summary>The most entries kept (older ones are dropped).</summary>
    public const int Capacity = 5000;

    private readonly Dictionary<DebugKind, DebugCategoryViewModel> _byKind;
    private readonly HashSet<ClassFolder> _hiddenClasses = new(ReferenceEqualityComparer.Instance);

    public DebuggerViewModel(SessionViewModel session)
    {
        Session = session;
        Categories =
        [
            new(DebugKind.Text, "Session text", "Each line received from the MUD.", false, true),
            new(DebugKind.Message, "#DEBUG messages", "Messages of the #DEBUG command.", true, false),
            new(DebugKind.Watch, "#WATCH values", "Values watched with #WATCH as they change.", true, false),
            new(DebugKind.Error, "Script errors", "Errors of zScript and Lua scripts.", true, false),
            new(DebugKind.ThreadStart, "Thread start", "A script runs (a trigger, alias, event, the command line) or a #THREAD starts.", false, true),
            new(DebugKind.ThreadEnd, "Thread end", "A script or thread ends, is stopped, suspended or starts waiting (#WAIT, #WAITFOR...).", false, true),
            new(DebugKind.ThreadResume, "Thread resume", "A thread goes on: its #WAIT is over, #WAITFOR matched, #RESUME.", false, true),
            new(DebugKind.Trigger, "Triggers", "Triggers as they fire, with their %1..%99 values.", true, true),
            new(DebugKind.LineChange, "Output line changes", "What #SUB, #CW, #PSUB and #GAG did to a line: its original text and the result.", true, true),
            new(DebugKind.Ansi, "ANSI codes", "The ANSI codes of each line from the MUD (what colour triggers match).", false, true),
            new(DebugKind.Raw, "Raw input/output", "The bytes received and sent, as #DEBUGFILE writes them, and the telnet options negotiated.", false, true),
            new(DebugKind.Sent, "Text sent", "Commands sent to the MUD: typed lines and #SEND text.", true, true),
            new(DebugKind.Variable, "Variable changes", "A variable (or another setting) changes value.", true, true),
            new(DebugKind.Compile, "Compiles", "A script is compiled (cached scripts are not compiled again).", false, true),
        ];
        _byKind = Categories.ToDictionary(c => c.Kind);
        foreach (var category in Categories)
            category.PropertyChanged += (_, _) =>
            {
                OnPropertyChanged(ShowPropertyOf(category.Kind));
                RecordingChanged?.Invoke();
            };
    }

    public SessionViewModel Session { get; }

    /// <summary>Every recorded entry, oldest first (at most <see cref="Capacity"/>).</summary>
    public ObservableCollection<DebugEntry> Entries { get; } = [];

    /// <summary>The entries shown: those of checked classes containing the search text.</summary>
    public ObservableCollection<DebugEntry> VisibleEntries { get; } = [];

    /// <summary>cMUD's Show list, in its order.</summary>
    public IReadOnlyList<DebugCategoryViewModel> Categories { get; }

    public string Title => $"Script Debugger — {Session.WindowName}";

    /// <summary>
    /// The debugger is on (cMUD's toolbar checkbox): the categories other than #DEBUG, #WATCH and errors are recorded
    /// only while it is. On while the window is open.
    /// </summary>
    [ObservableProperty] public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value) => RecordingChanged?.Invoke();

    /// <summary>Raised when what is recorded changes (the session subscribes to the sources it needs only then).</summary>
    public event Action? RecordingChanged;

    /// <summary>True when entries of <paramref name="kind"/> are recorded now.</summary>
    public bool Records(DebugKind kind) =>
        kind == DebugKind.Separator || _byKind.TryGetValue(kind, out var c) && c.IsShown && (IsEnabled || !c.NeedsEnabled);

    public bool ShowMessages { get => Shown(DebugKind.Message); set => Show(DebugKind.Message, value); }
    public bool ShowWatches { get => Shown(DebugKind.Watch); set => Show(DebugKind.Watch, value); }
    public bool ShowErrors { get => Shown(DebugKind.Error); set => Show(DebugKind.Error, value); }
    public bool ShowTriggers { get => Shown(DebugKind.Trigger); set => Show(DebugKind.Trigger, value); }
    public bool ShowSessionText { get => Shown(DebugKind.Text); set => Show(DebugKind.Text, value); }
    public bool ShowThreadStart { get => Shown(DebugKind.ThreadStart); set => Show(DebugKind.ThreadStart, value); }
    public bool ShowThreadEnd { get => Shown(DebugKind.ThreadEnd); set => Show(DebugKind.ThreadEnd, value); }
    public bool ShowThreadResume { get => Shown(DebugKind.ThreadResume); set => Show(DebugKind.ThreadResume, value); }
    public bool ShowLineChanges { get => Shown(DebugKind.LineChange); set => Show(DebugKind.LineChange, value); }
    public bool ShowAnsi { get => Shown(DebugKind.Ansi); set => Show(DebugKind.Ansi, value); }
    public bool ShowRaw { get => Shown(DebugKind.Raw); set => Show(DebugKind.Raw, value); }
    public bool ShowSent { get => Shown(DebugKind.Sent); set => Show(DebugKind.Sent, value); }
    public bool ShowVariables { get => Shown(DebugKind.Variable); set => Show(DebugKind.Variable, value); }
    public bool ShowCompiles { get => Shown(DebugKind.Compile); set => Show(DebugKind.Compile, value); }

    private bool Shown(DebugKind kind) => _byKind[kind].IsShown;

    private void Show(DebugKind kind, bool value) => _byKind[kind].IsShown = value;

    private static string ShowPropertyOf(DebugKind kind) => kind switch
    {
        DebugKind.Message => nameof(ShowMessages), DebugKind.Watch => nameof(ShowWatches), DebugKind.Error => nameof(ShowErrors),
        DebugKind.Trigger => nameof(ShowTriggers), DebugKind.Text => nameof(ShowSessionText), DebugKind.ThreadStart => nameof(ShowThreadStart),
        DebugKind.ThreadEnd => nameof(ShowThreadEnd), DebugKind.ThreadResume => nameof(ShowThreadResume), DebugKind.LineChange => nameof(ShowLineChanges),
        DebugKind.Ansi => nameof(ShowAnsi), DebugKind.Raw => nameof(ShowRaw), DebugKind.Sent => nameof(ShowSent),
        DebugKind.Variable => nameof(ShowVariables), _ => nameof(ShowCompiles),
    };

    /// <summary>The window is open.</summary>
    [ObservableProperty] public partial bool IsVisible { get; set; }

    /// <summary>Raised when the view should scroll to the newest entry.</summary>
    public event Action<DebugEntry>? EntryAdded;

    /// <summary>Records a message (from any thread; it is added on the UI thread). A trigger entry can carry its setting.</summary>
    public void Add(DebugKind kind, string text, ClassFolder? cls = null, SettingItem? setting = null)
    {
        if (!Records(kind)) return;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Append(kind, text, cls, setting);
        else Avalonia.Threading.Dispatcher.UIThread.Post(() => Append(kind, text, cls, setting));
    }

    private void Append(DebugKind kind, string text, ClassFolder? cls, SettingItem? setting)
    {
        if (kind == DebugKind.Separator && Entries.Count > 0 && Entries[^1].IsSeparator) return;
        var entry = new DebugEntry(DateTime.Now, kind, text, cls, setting);
        Entries.Add(entry);
        while (Entries.Count > Capacity)
        {
            var old = Entries[0];
            Entries.RemoveAt(0);
            if (VisibleEntries.Count > 0 && ReferenceEquals(VisibleEntries[0], old)) VisibleEntries.RemoveAt(0);
        }
        if (Passes(entry))
        {
            VisibleEntries.Add(entry);
            EntryAdded?.Invoke(entry);
        }
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>A horizontal rule ("-" as a #DEBUG message, Add Separator, a new command line).</summary>
    [RelayCommand]
    public void AddSeparator() => Add(DebugKind.Separator, "");

    [RelayCommand]
    private void Clear()
    {
        Entries.Clear();
        VisibleEntries.Clear();
        OnPropertyChanged(nameof(CountText));
    }

    [RelayCommand]
    private async Task Save()
    {
        var path = await Session.Shell.Windows.PickSaveFileAsync("Save debugger text", "debugger.txt", [new FileFilter("Text", "*.txt")]);
        if (path is null) return;
        await File.WriteAllLinesAsync(path, VisibleEntries.Select(e => e.IsSeparator ? new string('-', 60) : $"{e.TimeText} {e.KindText,-7} {e.Text}"));
    }

    // ------------------------------------------------------------------ search and the class tree

    /// <summary>Only entries containing this text (any case; their kind too) are shown.</summary>
    [ObservableProperty] public partial string SearchText { get; set; } = "";

    partial void OnSearchTextChanged(string value) => RefreshVisible();

    /// <summary>"12 of 340" while the search or the class tree hides entries, else the number of entries.</summary>
    public string CountText => VisibleEntries.Count == Entries.Count
        ? $"{Entries.Count} {(Entries.Count == 1 ? "entry" : "entries")}"
        : $"{VisibleEntries.Count} of {Entries.Count}";

    /// <summary>cMUD's class tree: the session's classes (windows, modules, packages and class folders).</summary>
    public ObservableCollection<DebugClassNode> Classes { get; } = [];

    /// <summary>
    /// Reloads the class tree from the session's settings (cMUD: "not updated automatically ... click the Refresh Class
    /// Tree button"). Classes unchecked before stay unchecked.
    /// </summary>
    [RelayCommand]
    public void RefreshClasses()
    {
        Classes.Clear();
        if (Session.Session?.Profile is not { } profile) return;
        foreach (var folder in profile.Root.Children.OfType<ClassFolder>()) Classes.Add(Node(folder));
        _hiddenClasses.RemoveWhere(f => f.Parent is null && !ReferenceEquals(f, profile.Root));
    }

    private DebugClassNode Node(ClassFolder folder)
    {
        var node = new DebugClassNode(folder) { IsChecked = !_hiddenClasses.Contains(folder), IsExpanded = folder.Parent is { IsRoot: true } };
        node.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(DebugClassNode.IsChecked)) return;
            if (node.IsChecked) _hiddenClasses.Remove(folder);
            else _hiddenClasses.Add(folder);
            RefreshVisible();
        };
        foreach (var child in folder.Children.OfType<ClassFolder>()) node.Children.Add(Node(child));
        return node;
    }

    /// <summary>Hides (or shows again) the messages of a class and its sub-classes.</summary>
    public void SetClassShown(ClassFolder folder, bool shown)
    {
        if (FindNode(Classes, folder) is { } node) node.IsChecked = shown;
        else
        {
            if (shown) _hiddenClasses.Remove(folder);
            else _hiddenClasses.Add(folder);
            RefreshVisible();
        }
    }

    private static DebugClassNode? FindNode(IEnumerable<DebugClassNode> nodes, ClassFolder folder)
    {
        foreach (var node in nodes)
        {
            if (ReferenceEquals(node.Folder, folder)) return node;
            if (FindNode(node.Children, folder) is { } found) return found;
        }
        return null;
    }

    private bool Passes(DebugEntry entry)
    {
        if (_hiddenClasses.Count > 0)
            for (var c = entry.Class; c is not null; c = c.Parent)
                if (_hiddenClasses.Contains(c)) return false;
        if (SearchText is not { Length: > 0 } search) return true;
        if (entry.IsSeparator) return false;
        return entry.Text.Contains(search, StringComparison.OrdinalIgnoreCase) || entry.KindText.Equals(search, StringComparison.OrdinalIgnoreCase);
    }

    private void RefreshVisible()
    {
        VisibleEntries.Clear();
        foreach (var entry in Entries)
            if (Passes(entry)) VisibleEntries.Add(entry);
        OnPropertyChanged(nameof(CountText));
    }

    // ------------------------------------------------------------------ GMCP inspector

    /// <summary>The GMCP packages received on the connection (the GMCP tab), newest data last refreshed.</summary>
    public ObservableCollection<GmcpPackageRow> GmcpPackages { get; } = [];

    [ObservableProperty] public partial GmcpPackageRow? SelectedGmcpPackage { get; set; }

    /// <summary>The selected package's stored (merged) data, indented.</summary>
    [ObservableProperty] public partial string GmcpDetail { get; set; } = "";

    /// <summary>What the server was told (Core.Supports) and the last Core.Ping round trip.</summary>
    [ObservableProperty] public partial string GmcpSummary { get; set; } = "";

    /// <summary>The GMCP tab is showing: it follows new messages.</summary>
    [ObservableProperty] public partial bool IsGmcpTabSelected { get; set; }

    private AzMud.Client.ClientSession? _gmcpClient;
    private bool _gmcpRefreshQueued;

    private AzMud.Client.ClientSession? GmcpClient => Session.Client?.Client;

    partial void OnIsVisibleChanged(bool value) => FollowGmcp(value && IsGmcpTabSelected);

    partial void OnIsGmcpTabSelectedChanged(bool value)
    {
        FollowGmcp(value && IsVisible);
        if (value) RefreshGmcp();
    }

    partial void OnSelectedGmcpPackageChanged(GmcpPackageRow? value) => GmcpDetail = value is null ? "" : DetailOf(value.Package);

    private void FollowGmcp(bool follow)
    {
        if (_gmcpClient is { } old) old.GmcpUpdated -= OnGmcpUpdated;
        _gmcpClient = follow ? GmcpClient : null;
        if (_gmcpClient is { } c) c.GmcpUpdated += OnGmcpUpdated;
    }

    private void OnGmcpUpdated(object? sender, AzMud.Client.Gmcp.GmcpUpdate update)
    {
        if (_gmcpRefreshQueued) return;
        _gmcpRefreshQueued = true;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            _gmcpRefreshQueued = false;
            RefreshGmcp();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>Re-reads the packages (and the selected one's data) from the session.</summary>
    [RelayCommand]
    public void RefreshGmcp()
    {
        var client = GmcpClient;
        var selected = SelectedGmcpPackage?.Package;
        var rows = client?.Gmcp.Packages.Select(p => new GmcpPackageRow(p.Package, p.Count, p.LastReceived.ToLocalTime().ToString("HH:mm:ss"), p.IsError)).ToList() ?? [];
        // Update in place so the selection survives a refresh.
        for (var i = 0; i < rows.Count; i++)
        {
            if (i < GmcpPackages.Count) { if (GmcpPackages[i] != rows[i]) GmcpPackages[i] = rows[i]; }
            else GmcpPackages.Add(rows[i]);
        }
        while (GmcpPackages.Count > rows.Count) GmcpPackages.RemoveAt(GmcpPackages.Count - 1);
        SelectedGmcpPackage = selected is null ? null : GmcpPackages.FirstOrDefault(r => r.Package == selected);
        GmcpDetail = SelectedGmcpPackage is { } row ? DetailOf(row.Package) : "";
        GmcpSummary = client is null
            ? "Not a client session."
            : !client.IsGmcpActive
                ? "GMCP is not active on this connection."
                : $"Supports: {string.Join(", ", client.GmcpSupports)}" + (client.GmcpPingMs is { } ping ? $"   Ping: {ping:0} ms" : "");
    }

    private string DetailOf(string package)
    {
        if (GmcpClient is not { } client) return "";
        if (client.Gmcp.Errors.TryGetValue(package, out var raw)) return "Not valid JSON:\n" + raw;
        if (client.Gmcp.Get(package) is not { } node) return client.Gmcp.Data.TryGetValue(package, out var text) ? text : "";
        using var ms = new MemoryStream();
        using (var w = new System.Text.Json.Utf8JsonWriter(ms, new System.Text.Json.JsonWriterOptions
               { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            node.WriteTo(w);
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    public void Dispose()
    {
        FollowGmcp(false);
        Entries.Clear();
        VisibleEntries.Clear();
        Classes.Clear();
    }
}

/// <summary>One GMCP package in the debugger's GMCP tab.</summary>
public sealed record GmcpPackageRow(string Package, int Count, string LastReceived, bool IsError)
{
    public string CountText => Count == 1 ? "1 message" : $"{Count} messages";
}
