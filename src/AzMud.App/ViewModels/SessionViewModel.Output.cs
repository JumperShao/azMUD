using AzMud.App.Controls;
using AzMud.App.Preferences;
using AzMud.Client.Mxp;
using AzMud.Core.Model;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The output's timestamps (cMUD's <c>ShowTime</c>, <c>DeltaTime</c> and time format; #STYLE 3 colours them), its
/// clickable web addresses (<c>UrlLinks</c>) and its right-click menu: the session's #MENU items (cMUD's Menus) and an
/// MXP <c>&lt;send&gt;</c> link's commands, with the link's hints as their captions.
/// </summary>
public sealed partial class SessionViewModel : IOutputMenuProvider
{
    /// <summary>The output shows a timestamp column (View › Timestamps, <c>ShowTime</c>).</summary>
    [ObservableProperty] public partial bool ShowTimestamps { get; set; }

    /// <summary>The timestamps are the time since the previous line (<c>DeltaTime</c>).</summary>
    [ObservableProperty] public partial bool DeltaTimestamps { get; set; }

    /// <summary>The timestamps' <c>%time</c> format.</summary>
    [ObservableProperty] public partial string TimestampFormat { get; set; } = PreferenceCatalog.DefaultTimestampFormat;

    /// <summary>#STYLE 3's colour of the timestamps, or null (the text colour, dimmed).</summary>
    [ObservableProperty] public partial IBrush? TimestampForeground { get; set; }

    /// <summary>Web addresses in the text are links (<c>UrlLinks</c>).</summary>
    [ObservableProperty] public partial bool DetectUrls { get; set; } = true;

    /// <summary>View › Timestamps: the session's own <c>ShowTime</c> value (the application's without a session).</summary>
    [RelayCommand]
    private void ToggleTimestamps() => Shell.Prefs.Set("ShowTime", _session?.Profile, PreferenceValues.Bool(!ShowTimestamps));

    private void ApplyOutputPreferences(PreferenceService p, Profile? profile)
    {
        ShowTimestamps = p.GetBool("ShowTime", profile);
        DeltaTimestamps = p.GetBool("DeltaTime", profile);
        TimestampFormat = p.Get(PreferenceCatalog.TimestampFormatId, profile);
        DetectUrls = p.GetBool("UrlLinks", profile);
        foreach (var window in NamedWindows) window.DetectUrls = DetectUrls;
    }

    // ------------------------------------------------------------------ the right-click menu

    /// <summary>
    /// The output's context menu for the place right-clicked (%selword and %selline are that place's by now): an MXP send
    /// link's commands instead of the standard menu (cMUD: "if you right-click on the hyperlink, you will get a popup menu"),
    /// a web link's Open and Copy, then the #MENU items with their sub-menus.
    /// </summary>
    public OutputMenuContent MenuFor(OutputClick? click)
    {
        string? web = null;
        if (click?.Link is { } link)
        {
            if (link.StartsWith("mxp:", StringComparison.OrdinalIgnoreCase))
            {
                var mxp = MxpLink.Parse(link);
                if (mxp.Kind == MxpLinkKind.Send && mxp.Commands.Count > 0)
                    return new OutputMenuContent(mxp.MenuItems.Select(i => new OutputMenuEntry(i.Label, () => RunLinkCommand(i.Label, i.Command, mxp.Prompt), ToolTip: i.Command)).ToList(),
                        ReplaceStandard: true);
                web = mxp.Url;
            }
            else web = link;
        }
        var entries = new List<OutputMenuEntry>();
        if (web is not null && Uri.TryCreate(web, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
        {
            entries.Add(new OutputMenuEntry("Open Link", () => Shell.Windows.OpenUri(uri), ToolTip: uri.ToString()));
            entries.Add(new OutputMenuEntry("Copy Link Address", () => Shell.Clipboard?.SetText(uri.ToString())));
            entries.Add(new OutputMenuEntry("-"));
        }
        entries.AddRange(MenuEntries());
        // cMUD's quick-create keys (Ctrl-Y make trigger, Ctrl-A make alias) as menu items: from the selection or this line.
        if (QuickCreateEntries(click) is { Count: > 0 } quick)
        {
            if (entries.Count > 0 && !entries[^1].IsSeparator) entries.Add(new OutputMenuEntry("-"));
            entries.AddRange(quick);
        }
        if (entries.Count > 0 && entries[^1].IsSeparator) entries.RemoveAt(entries.Count - 1);
        return new OutputMenuContent(entries);
    }

    /// <summary>
    /// The #MENU items of the output's context menu: the session's enabled menu items (by priority), except those that
    /// only make up a sub-menu (in a class another item names as its sub-menu, or a class marked as a sub-menu) or a
    /// menu button's menu (in a class with a menu button). Captions are expanded when the menu opens.
    /// </summary>
    internal IReadOnlyList<OutputMenuEntry> MenuEntries()
    {
        if (_session?.Profile is not { } profile) return [];
        var items = profile.Active<MenuItem>().ToList();
        if (items.Count == 0) return [];
        var subMenus = new HashSet<ClassFolder>(ReferenceEqualityComparer.Instance);
        foreach (var item in items)
            if (item.SubMenuClass is { Length: > 0 } name && ButtonMenuItemViewModel.FindMenuClass(profile.Root, name) is { } cls) subMenus.Add(cls);
        bool OnlyForSubMenu(MenuItem m) =>
            m.Parent is { } parent && (subMenus.Contains(parent) || (parent.Flags & ClassFlags.SubMenu) != 0
                                       || !parent.IsRoot && parent.Children.OfType<Button>().Any(b => b.Type == ButtonType.Menu));
        var entries = new List<OutputMenuEntry>();
        foreach (var item in items.Where(m => !OnlyForSubMenu(m)))
            entries.Add(Entry(ButtonMenuItemViewModel.ForItem(item, profile.Root, item.Parent, RunScript, 0, ExpandCaption, c => MenuCaption = c)));
        return entries;
    }

    /// <summary>
    /// The menu bar's Scripts menu (cMUD places menu objects and menu classes on its main menu with Customize; azMUD has
    /// no menu customising, so they get a menu of their own): the #MENU items of the right-click menu, then each menu
    /// class those items do not already show as a sub-menu (a class marked as a sub-menu class, or the class of a menu
    /// button) as a sub-menu with the class's name. Empty without a session or menu items. Captions are expanded now.
    /// </summary>
    internal IReadOnlyList<OutputMenuEntry> ScriptMenuBarEntries()
    {
        if (_session?.Profile is not { } profile) return [];
        var entries = MenuEntries().ToList();
        var root = profile.Root;
        var shown = new HashSet<ClassFolder>(ReferenceEqualityComparer.Instance);
        foreach (var item in profile.Active<MenuItem>())
            if (item.SubMenuClass is { Length: > 0 } name && ButtonMenuItemViewModel.FindMenuClass(root, name) is { } cls) shown.Add(cls);
        var classes = new List<OutputMenuEntry>();
        foreach (var cls in root.Descendants().OfType<ClassFolder>())
        {
            if (!cls.IsEffectivelyEnabled || shown.Contains(cls)) continue;
            var isMenuClass = (cls.Flags & ClassFlags.SubMenu) != 0 || cls.Children.OfType<Button>().Any(b => b.Type == ButtonType.Menu);
            if (!isMenuClass) continue;
            var items = ButtonMenuItemViewModel.ForClass(cls, RunScript, 0, ExpandCaption, c => MenuCaption = c);
            if (items.Count > 0) classes.Add(new OutputMenuEntry(cls.Name, null, items.Select(Entry).ToList()));
        }
        if (entries.Count > 0 && classes.Count > 0) entries.Add(new OutputMenuEntry("-"));
        entries.AddRange(classes);
        return entries;
    }

    private static OutputMenuEntry Entry(ButtonMenuItemViewModel vm) =>
        vm.IsSeparator ? new OutputMenuEntry("-")
        : new OutputMenuEntry(vm.Caption, () => vm.ClickCommand.Execute(null), vm.Children?.Select(Entry).ToList());

    /// <summary>
    /// A command of an MXP send link: sent as though typed (aliases run), or with the link's <c>prompt</c> flag put on
    /// the command line for the user to finish. %caption is the item's caption while it runs.
    /// </summary>
    private void RunLinkCommand(string caption, string command, bool prompt)
    {
        MenuCaption = caption;
        if (prompt)
        {
            Input.SetText(command);
            Shell.RequestInputFocus();
            return;
        }
        if (SendLinkVerbatim(command)) return; // MXPCommandMenu off
        SubmitInput(command);
    }
}
