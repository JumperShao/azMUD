using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// Opening sessions from the sessions list (connected or offline), cMUD's composite sessions (File › Save Session As…:
/// one entry that opens several sessions together) and the <c>RestoreSessions</c> preference (the tabs open when azMUD
/// quit are opened again at the next start).
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>The profile option of a composite session: its members' names, one per line (<c>\toffline</c> after an offline one).</summary>
    public const string CompositeKey = "azmud.composite";

    private bool _sessionsRecorded;

    /// <summary>A composite session (cMUD's "Save Session As"): an entry that opens several sessions.</summary>
    public static bool IsComposite(Profile profile) => profile.Options.TryGetValue(CompositeKey, out var v) && v.Trim().Length > 0;

    /// <summary>The members of a composite session: each session's name and whether it opens offline.</summary>
    public static IReadOnlyList<(string Name, bool Offline)> CompositeMembers(Profile profile) =>
        profile.Options.TryGetValue(CompositeKey, out var v) ? ParseEntries(v.Split('\n')) : [];

    private static List<(string Name, bool Offline)> ParseEntries(IEnumerable<string> lines) =>
        lines.Select(l => l.TrimEnd('\r'))
            .Where(l => l.Trim().Length > 0)
            .Select(l => l.Split('\t') is var parts && parts.Length > 1 && parts[1].Trim().Equals("offline", StringComparison.OrdinalIgnoreCase)
                ? (parts[0].Trim(), true)
                : (parts[0].Trim(), false))
            .ToList();

    private static string Entry(SessionViewModel tab) => tab.Session!.Profile.Name + (tab.IsConnected ? "" : "\toffline");

    /// <summary>
    /// Opens what the sessions list chose: the session (connected, or offline), or each member of a composite session in
    /// its own tab. Returns the tabs opened.
    /// </summary>
    public IReadOnlyList<SessionViewModel> OpenSession(SessionChoice choice) => OpenSession(choice, null);

    /// <summary>As <see cref="OpenSession(SessionChoice)"/>, opening only the sessions <paramref name="allow"/> lets through.</summary>
    private IReadOnlyList<SessionViewModel> OpenSession(SessionChoice choice, Func<Profile, bool>? allow)
    {
        if (!IsComposite(choice.Profile)) return allow?.Invoke(choice.Profile) == false ? [] : [ConnectTo(choice.Profile, connect: !choice.Offline)];
        var tabs = new List<SessionViewModel>();
        var missing = new List<string>();
        foreach (var (name, offline) in CompositeMembers(choice.Profile))
        {
            if (Library.Find(name) is { } member && !IsComposite(member))
            {
                if (allow?.Invoke(member) != false) tabs.Add(ConnectTo(member, connect: !offline && !choice.Offline));
            }
            else missing.Add(name);
        }
        if (missing.Count > 0)
            StatusText = $"{choice.Profile.Name}: no session called {string.Join(", ", missing.Select(m => $"“{m}”"))}.";
        if (tabs.Count > 0) Activate(tabs[0]);
        return tabs;
    }

    /// <summary>
    /// File › Save Session As… (cMUD's composite session): saves the sessions open in the tabs as one entry of the
    /// sessions list, which opens them all together (each with its own saved layout). Asks for the name.
    /// </summary>
    [RelayCommand]
    private async Task SaveSessionAs()
    {
        var open = OpenSessionTabs().ToList();
        if (open.Count == 0)
        {
            StatusText = "Open the sessions to save together first.";
            return;
        }
        var suggested = string.Join(" + ", open.Select(t => t.Session!.Profile.Name));
        var name = Dialogs is { } dialogs ? await dialogs.PromptAsync("Save the open sessions as one session called:", suggested, password: false) : suggested;
        if (string.IsNullOrWhiteSpace(name)) return;
        SaveComposite(name.Trim(), open);
    }

    /// <summary>
    /// Saves <paramref name="tabs"/> (the open session tabs by default) as the composite session <paramref name="name"/>,
    /// replacing a composite of that name. Returns it, or null when a session that is not a composite has the name.
    /// </summary>
    public Profile? SaveComposite(string name, IReadOnlyList<SessionViewModel>? tabs = null)
    {
        tabs ??= OpenSessionTabs().ToList();
        var existing = Library.Find(name);
        if (existing is not null && !IsComposite(existing))
        {
            StatusText = $"A session called “{name}” already exists; choose another name.";
            return null;
        }
        var profile = existing ?? new Profile { Name = name, Host = "", Port = 23 };
        profile.Options[CompositeKey] = string.Join("\n", tabs.Select(Entry));
        foreach (var tab in tabs) tab.SaveLayout(force: true);
        if (existing is null) Library.Add(profile);
        else Library.Save(profile);
        StatusText = $"Saved {name}: it opens {string.Join(", ", tabs.Select(t => t.Session!.Profile.Name))}.";
        return profile;
    }

    /// <summary>The tabs showing a saved session (not the empty tab, not an ad-hoc #SESSION host:port).</summary>
    private IEnumerable<SessionViewModel> OpenSessionTabs() =>
        Sessions.Where(s => s.Session?.Profile is { } p && Library.Profiles.Contains(p) && !IsComposite(p));

    /// <summary>Keeps the open tabs for the next start (<c>RestoreSessions</c>); once, as azMUD closes.</summary>
    internal void RecordOpenSessions()
    {
        if (_sessionsRecorded || _disposed) return;
        _sessionsRecorded = true;
        var tabs = OpenSessionTabs().ToList();
        var entries = tabs.Select(Entry).ToList();
        var active = Math.Max(0, tabs.IndexOf(_active));
        if (entries.SequenceEqual(Preferences.OpenSessions) && active == Preferences.ActiveSession) return;
        Preferences.OpenSessions = entries;
        Preferences.ActiveSession = active;
        SavePreferences();
    }

    /// <summary>
    /// At startup, with <c>RestoreSessions</c> on: opens the tabs that were open when azMUD quit (connected ones connect,
    /// the others open offline) and activates the one that was active. False when there was nothing to open.
    /// </summary>
    private async Task<bool> RestoreOpenSessionsAsync()
    {
        if (!Prefs.GetBool("RestoreSessions", null) || Preferences.OpenSessions.Count == 0) return false;
        var tabs = new List<SessionViewModel>();
        foreach (var (name, offline) in ParseEntries(Preferences.OpenSessions))
            if (Library.Find(name) is { } profile && !IsComposite(profile)
                && await ConfirmSessionAccessAsync(profile, SessionAccess.Open) && !_disposed) // "Prompt for password"
                tabs.Add(ConnectTo(profile, connect: !offline));
        if (tabs.Count == 0) return false;
        Activate(tabs[Math.Clamp(Preferences.ActiveSession, 0, tabs.Count - 1)]);
        return true;
    }
}
