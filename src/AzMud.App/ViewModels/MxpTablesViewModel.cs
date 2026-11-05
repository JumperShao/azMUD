using System.Collections.ObjectModel;
using AzMud.Client.Mxp;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The script debugger's MXP tab: cMUD's MXP Elements and Entities pages for one session. It lists the elements the MUD
/// defined, the ones <c>#MXP</c> defined (User) and the built-in ones, each with a switch (cMUD's checkbox: an element
/// switched off is ignored and its text shown plainly; kept in the session's <c>MXPDisabledElements</c> preference),
/// and the entities with their values (not a PRIVATE one's). Refresh reads them again.
/// </summary>
public sealed partial class MxpTablesViewModel(SessionViewModel session) : ViewModelBase
{
    /// <summary>The origin filter's choices (cMUD's tabs at the bottom of the pages).</summary>
    public static IReadOnlyList<string> Filters { get; } = ["All", "MUD", "User", "System"];

    public ObservableCollection<MxpElementRow> Elements { get; } = [];

    public ObservableCollection<MxpEntitySummary> Entities { get; } = [];

    /// <summary>Which origin is shown: All, MUD, User or System.</summary>
    [ObservableProperty] public partial string Filter { get; set; } = "All";

    [ObservableProperty] public partial string Summary { get; set; } = "";

    partial void OnFilterChanged(string value) => Refresh();

    /// <summary>The tab is shown: it reads the tables when it is selected.</summary>
    [ObservableProperty] public partial bool IsShown { get; set; }

    partial void OnIsShownChanged(bool value)
    {
        if (value) Refresh();
    }

    /// <summary>Reads the session's tables again.</summary>
    [RelayCommand]
    public void Refresh()
    {
        Elements.Clear();
        Entities.Clear();
        if (session.Client?.Client is not { } client)
        {
            Summary = "No session.";
            return;
        }
        var disabled = new HashSet<string>(client.Options.Mxp.DisabledElements, StringComparer.OrdinalIgnoreCase);
        bool Shown(MxpElementOrigin origin) => Filter switch
        {
            "MUD" => origin == MxpElementOrigin.Mud,
            "User" => origin == MxpElementOrigin.User,
            "System" => origin == MxpElementOrigin.System,
            _ => true,
        };
        var elements = client.DescribeMxpElements();
        foreach (var e in elements.Where(e => Shown(e.Origin))) Elements.Add(new MxpElementRow(e, !disabled.Contains(e.Name), SetEnabled));
        var entities = client.DescribeMxpEntities();
        foreach (var e in entities.Where(e => Shown(e.Origin))) Entities.Add(e);
        var mud = elements.Count(e => e.Origin == MxpElementOrigin.Mud);
        Summary = (client.Mxp is null ? "MXP is off for this connection. " : "")
                  + $"{mud} element{(mud == 1 ? "" : "s")} from the MUD, {elements.Count(e => e.Origin == MxpElementOrigin.User)} from #MXP, "
                  + $"{entities.Count(e => e.Origin != MxpElementOrigin.System)} entit{(entities.Count(e => e.Origin != MxpElementOrigin.System) == 1 ? "y" : "ies")}"
                  + (disabled.Count > 0 ? $"; {disabled.Count} switched off." : ".");
    }

    /// <summary>Switches an element on or off for the session (its <c>MXPDisabledElements</c> preference, applied at once).</summary>
    public void SetEnabled(string name, bool enabled)
    {
        if (session.Session?.Profile is not { } profile) return;
        var prefs = session.Shell.Prefs;
        var list = prefs.Get("MXPDisabledElements", profile).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(n => !string.Equals(n, name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!enabled) list.Add(name);
        prefs.Set("MXPDisabledElements", profile, string.Join("\n", list));
    }
}

/// <summary>A row of the MXP elements list, with cMUD's enable checkbox.</summary>
public sealed partial class MxpElementRow : ViewModelBase
{
    private readonly Action<string, bool> _setEnabled;

    public MxpElementRow(MxpElementSummary element, bool enabled, Action<string, bool> setEnabled)
    {
        Element = element;
        _setEnabled = setEnabled;
        _enabled = enabled;
    }

    public MxpElementSummary Element { get; }

    public string Name => Element.Name;

    public string Origin => Element.Origin switch
    {
        MxpElementOrigin.Mud => "MUD",
        MxpElementOrigin.User => "User",
        _ => "System",
    };

    /// <summary>Open or secure, empty, the line tag and the flag.</summary>
    public string Kind => string.Join(", ", new[]
    {
        Element.Open ? "open" : "secure",
        Element.Empty ? "empty" : null,
        Element.LineTag is { } tag ? $"tag {tag}" : null,
        Element.Flag is { Length: > 0 } flag ? $"flag {flag}" : null,
    }.OfType<string>());

    public string Details => string.Join("  ", new[] { Element.Attributes.Length > 0 ? $"({Element.Attributes})" : null, Element.Definition }.OfType<string>());

    private bool _enabled;

    /// <summary>cMUD's checkbox: off, the element's tags are ignored.</summary>
    public bool IsEnabled
    {
        get => _enabled;
        set
        {
            if (!SetProperty(ref _enabled, value)) return;
            _setEnabled(Name, value);
        }
    }
}
