using AzMud.App.Docking;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's Load Layout and Save Layout: the tab's window layout saved under a name for the session (View › Save Layout
/// As…), loaded again (Layout › Load Layout…), and an application-wide default layout (Layout › Save Layout as Default) that
/// sessions without a layout of their own start with.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>What Load Layout lists for the default layout and azMUD's built-in one.</summary>
    public const string DefaultLayoutCaption = "Default layout (all sessions)";

    public const string BuiltInLayoutCaption = "azMUD's built-in layout";

    /// <summary>The layout a session opens with: its own, else the application-wide default, else azMUD's (null).</summary>
    private LayoutState? StartingLayout(AzMud.Core.Model.Profile profile) => Shell.Layouts.Load(profile) ?? Shell.Layouts.LoadDefault();

    /// <summary>Layout › Save Layout As…: asks for a name and saves the tab's layout under it for this session.</summary>
    [RelayCommand]
    public async Task SaveLayoutAs()
    {
        if (_session?.Profile is not { } profile || Dialogs is not { } dialogs) return;
        var existing = Shell.Layouts.NamedLayouts(profile);
        var suggestion = existing.Count == 0 ? "My layout" : $"Layout {existing.Count + 1}";
        var name = (await dialogs.PromptAsync("Save the window layout as:", suggestion, password: false))?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        SaveLayoutAs(name);
    }

    /// <summary>Saves the tab's layout under <paramref name="name"/> for this session.</summary>
    public void SaveLayoutAs(string name)
    {
        if (_session?.Profile is not { } profile) return;
        Shell.Layouts.SaveNamed(profile, name, Layout.Capture());
        StatusText = $"Window layout saved as \"{name}\".";
    }

    /// <summary>Layout › Save Layout as Default: the tab's layout becomes the one sessions without their own start with.</summary>
    [RelayCommand]
    public void SaveDefaultLayout()
    {
        var state = Layout.Capture();
        state.SessionWindow = null; // every session opening in a window of its own is not what a default layout is for
        Shell.Layouts.SaveDefault(state);
        StatusText = "Window layout saved as the default for all sessions.";
    }

    /// <summary>Layout › Load Layout…: picks a layout of this session (or the default, or azMUD's built-in one) and applies it.</summary>
    [RelayCommand]
    public async Task LoadLayout()
    {
        if (Dialogs is not { } dialogs) return;
        var profile = _session?.Profile;
        var names = profile is null ? [] : Shell.Layouts.NamedLayouts(profile).ToList();
        var items = names.Select(n => new PickItem(n, n)).ToList();
        var hasDefault = Shell.Layouts.LoadDefault() is not null;
        if (hasDefault) items.Add(new PickItem(DefaultLayoutCaption, DefaultLayoutCaption));
        items.Add(new PickItem(BuiltInLayoutCaption, BuiltInLayoutCaption));
        var picked = await dialogs.PickAsync("Load which window layout?", items, multiple: false);
        if (picked is not [var index] || index < 0 || index >= items.Count) return;
        if (index < names.Count) LoadLayout(names[index]);
        else if (hasDefault && index == names.Count) LoadLayout(DefaultLayoutCaption);
        else LoadLayout(BuiltInLayoutCaption);
    }

    /// <summary>
    /// Applies the session's layout called <paramref name="name"/> (or <see cref="DefaultLayoutCaption"/>,
    /// <see cref="BuiltInLayoutCaption"/>) and keeps it as the session's layout; false when there is no such layout.
    /// </summary>
    public bool LoadLayout(string name)
    {
        LayoutState? state;
        if (name == BuiltInLayoutCaption) state = null;
        else if (name == DefaultLayoutCaption) state = Shell.Layouts.LoadDefault();
        else state = _session?.Profile is { } profile ? Shell.Layouts.LoadNamed(profile, name) : null;
        if (state is null && name != BuiltInLayoutCaption)
        {
            StatusText = $"There is no window layout called \"{name}\".";
            return false;
        }
        if (state is null) Layout.Reset();
        else Layout.Restore(state, mapOpen: IsMapperVisible);
        SaveLayout(force: true);
        StatusText = $"Window layout \"{name}\" loaded.";
        return true;
    }
}
