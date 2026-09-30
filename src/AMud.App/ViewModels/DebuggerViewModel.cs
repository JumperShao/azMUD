using System.Collections.ObjectModel;
using AMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>What a debugger message is about.</summary>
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
}

/// <summary>One line of the script debugger.</summary>
public sealed record DebugEntry(DateTime Time, DebugKind Kind, string Text)
{
    public string TimeText => Time.ToString("HH:mm:ss.fff");

    public string KindText => Kind switch
    {
        DebugKind.Message => "debug",
        DebugKind.Watch => "watch",
        DebugKind.Error => "error",
        DebugKind.Trigger => "trigger",
        DebugKind.Text => "text",
        _ => "",
    };

    public bool IsSeparator => Kind == DebugKind.Separator;

    public bool IsError => Kind == DebugKind.Error;
}

/// <summary>
/// cMUD's Script Debugger for one session (#DEBUG, Window › Script Debugger): #DEBUG messages, #WATCH values, script
/// errors of both engines, and, while <see cref="IsEnabled"/>, a trace of the triggers that fire (with their captures)
/// and optionally the session text. The Show options pick what is recorded; Clear, Add Separator and Save as in cMUD
/// (a separator is also added for every command line entered while it is enabled).
/// </summary>
public sealed partial class DebuggerViewModel(SessionViewModel session) : ViewModelBase, IDisposable
{
    /// <summary>The most entries kept (older ones are dropped).</summary>
    public const int Capacity = 5000;

    public SessionViewModel Session { get; } = session;

    public ObservableCollection<DebugEntry> Entries { get; } = [];

    public string Title => $"Script Debugger — {Session.WindowName}";

    /// <summary>
    /// The debugger is on (cMUD's toolbar checkbox): trigger traces, session text and command separators are
    /// recorded. #DEBUG messages, watches and errors are always kept. On while the window is open.
    /// </summary>
    [ObservableProperty] public partial bool IsEnabled { get; set; }

    [ObservableProperty] public partial bool ShowMessages { get; set; } = true;
    [ObservableProperty] public partial bool ShowWatches { get; set; } = true;
    [ObservableProperty] public partial bool ShowErrors { get; set; } = true;
    [ObservableProperty] public partial bool ShowTriggers { get; set; } = true;
    [ObservableProperty] public partial bool ShowSessionText { get; set; }

    /// <summary>The window is open.</summary>
    [ObservableProperty] public partial bool IsVisible { get; set; }

    /// <summary>Raised when the view should scroll to the newest entry.</summary>
    public event Action<DebugEntry>? EntryAdded;

    /// <summary>Records a message (on the UI thread).</summary>
    public void Add(DebugKind kind, string text)
    {
        var show = kind switch
        {
            DebugKind.Message => ShowMessages,
            DebugKind.Watch => ShowWatches,
            DebugKind.Error => ShowErrors,
            DebugKind.Trigger => IsEnabled && ShowTriggers,
            DebugKind.Text => IsEnabled && ShowSessionText,
            _ => true,
        };
        if (!show) return;
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) Append(kind, text);
        else Avalonia.Threading.Dispatcher.UIThread.Post(() => Append(kind, text));
    }

    private void Append(DebugKind kind, string text)
    {
        if (kind == DebugKind.Separator && Entries.Count > 0 && Entries[^1].IsSeparator) return;
        var entry = new DebugEntry(DateTime.Now, kind, text);
        Entries.Add(entry);
        while (Entries.Count > Capacity) Entries.RemoveAt(0);
        EntryAdded?.Invoke(entry);
    }

    /// <summary>A horizontal rule ("-" as a #DEBUG message, Add Separator, a new command line).</summary>
    [RelayCommand]
    public void AddSeparator() => Add(DebugKind.Separator, "");

    [RelayCommand]
    private void Clear() => Entries.Clear();

    [RelayCommand]
    private async Task Save()
    {
        var path = await Session.Shell.Windows.PickSaveFileAsync("Save debugger text", "debugger.txt", [new FileFilter("Text", "*.txt")]);
        if (path is null) return;
        await File.WriteAllLinesAsync(path, Entries.Select(e => e.IsSeparator ? new string('-', 60) : $"{e.TimeText} {e.KindText,-7} {e.Text}"));
    }

    public void Dispose() => Entries.Clear();
}
