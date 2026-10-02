using AMud.App.Claude;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// The package editor's side of the Claude assistant: Ask Claude (the toolbar's ✦ button, Edit › Ask Claude…, the tree's
/// menu), shown only while Claude Code is installed, opens the Claude pane (docked in the editor window) with the
/// selected class and setting as context; what Claude may read of the settings (the drafts as edited, <see cref="ClaudeSettings"/>); the sandbox's
/// copy of them (<see cref="ClaudeSandboxProfile"/>); and Add to package, which puts proposed settings in as new unsaved
/// drafts (<see cref="AddClaudeDrafts"/>), as Make Button does: nothing is saved until Save.
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    /// <summary>Claude Code is installed: Ask Claude is shown.</summary>
    public bool IsClaudeAvailable => Options.Claude?.IsAvailable == true;

    private void InitClaude()
    {
        if (Options.Claude is not { } claude) return;
        claude.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ClaudeIntegration.IsAvailable)) return;
            OnPropertyChanged(nameof(IsClaudeAvailable));
            AskClaudeCommand.NotifyCanExecuteChanged();
        };
    }

    /// <summary>
    /// Shows the Claude pane docked in this editor's window (set by the window); false when it cannot (no window: the
    /// session window's pane opens instead).
    /// </summary>
    public Func<bool>? ShowClaudePane { get; set; }

    /// <summary>
    /// Ask Claude…: the Claude pane, about the selected class (or the selected setting's) and the selected setting, with the
    /// keyboard in its message box: docked in this window (where it was last), else in the session window.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsClaudeAvailable))]
    private void AskClaude()
    {
        var setting = Selected is { } node and not ClassNodeViewModel ? ScriptCheck.Describe(node.Current) : null;
        var target = ClaudeTargetClass();
        if (Options.ClaudeChat?.Invoke() is { } chat && ShowClaudePane is { } show)
        {
            chat.SetContext(target, setting);
            if (show())
            {
                chat.RequestFocus();
                return;
            }
        }
        Options.AskClaude?.Invoke(target, setting);
    }

    /// <summary>The class new settings go in: the selected class, else the selected setting's, else the class shown.</summary>
    public string ClaudeTargetClass() => PathOf(Selected as ClassNodeViewModel ?? Selected?.Parent ?? CurrentClass);

    /// <summary>The class path of a class node ("" for none: the top level).</summary>
    internal static string PathOf(ClassNodeViewModel? node)
    {
        var parts = new List<string>();
        for (SettingNodeViewModel? n = node; n is not null; n = n.Parent) parts.Insert(0, n.Current.Name);
        return string.Join('/', parts);
    }

    /// <summary>Every setting as edited (drafts and new settings included, deleted ones left out), as Claude sees them.</summary>
    public IReadOnlyList<ClaudeSettingInfo> ClaudeSettings()
    {
        var list = new List<ClaudeSettingInfo>();
        void Walk(IEnumerable<SettingNodeViewModel> nodes, string path)
        {
            foreach (var n in nodes)
            {
                if (n is ClassNodeViewModel c) Walk(c.Children, path.Length == 0 ? c.Current.Name : path + "/" + c.Current.Name);
                else list.Add(ClaudeContextSnapshot.Describe(n.Current, path));
            }
        }
        Walk(Nodes, "");
        return list;
    }

    /// <summary>The class paths in the tree, as edited.</summary>
    public IReadOnlyList<string> ClaudeClassPaths()
    {
        var list = new List<string>();
        void Walk(IEnumerable<SettingNodeViewModel> nodes, string path)
        {
            foreach (var c in nodes.OfType<ClassNodeViewModel>())
            {
                var p = path.Length == 0 ? c.Current.Name : path + "/" + c.Current.Name;
                list.Add(p);
                Walk(c.Children, p);
            }
        }
        Walk(Nodes, "");
        return list;
    }

    /// <summary>
    /// A detached copy of the session's settings as edited (the drafts), for the sandbox: what Claude's simulations run
    /// with. Nothing in it is shared with the live settings.
    /// </summary>
    public Profile ClaudeSandboxProfile()
    {
        // The tree as edited, then copied as the sandbox copies a profile (the special characters and colour codes too).
        var edited = new Profile { Name = Profile.Name, Encoding = Profile.Encoding, ColorCodes = Profile.ColorCodes, Syntax = Profile.Syntax };
        foreach (var (key, value) in Profile.Options) edited.Options[key] = value;
        foreach (var node in Nodes) edited.Root.Add(Detached(node));
        return ClaudeSimulator.CopyForSandbox(edited);

        static SettingItem Detached(SettingNodeViewModel node)
        {
            if (node is not ClassNodeViewModel c) return node.Current.Clone(newIds: false);
            var folder = new ClassFolder();
            folder.CopyFrom(c.Current);
            foreach (var child in c.Children) folder.Add(Detached(child));
            return folder;
        }
    }

    /// <summary>
    /// Add to package: <paramref name="settings"/> become new settings in the tree (copies), each in its class; classes that
    /// do not exist are created (new too). One Undo step; nothing is saved until Save. Returns how many were added.
    /// </summary>
    public int AddClaudeDrafts(IReadOnlyList<ProposedSetting> settings)
    {
        if (settings.Count == 0) return 0;
        SettingNodeViewModel? first = null;
        var topLevel = false;
        using (UndoGroup("Add Claude's settings"))
        {
            foreach (var proposed in settings)
            {
                var (parent, missing) = FindClassNode(proposed.ClassPath);
                SettingItem item = proposed.Item.Clone(newIds: true);
                // The classes that are not there yet: new ones, around the setting.
                for (var i = missing.Count - 1; i >= 0; i--)
                {
                    var folder = new ClassFolder { Name = missing[i] };
                    folder.Add(item);
                    item = folder;
                }
                var node = InsertDraft(item, parent);
                topLevel |= parent is null;
                first ??= FirstLeaf(node);
            }
        }
        if (topLevel) RefreshPackages();
        if (IsFiltering) ClearFilters();
        else ApplyFilter();
        if (first is not null)
        {
            for (var p = first.Parent; p is not null; p = p.Parent) p.IsExpanded = true;
            Selected = first;
        }
        StatusText = $"{settings.Count} setting{(settings.Count == 1 ? "" : "s")} from Claude added: not saved yet (Save keeps them, Revert throws them away).";
        return settings.Count;

        static SettingNodeViewModel FirstLeaf(SettingNodeViewModel node)
        {
            while (node is ClassNodeViewModel { Children.Count: > 0 } c) node = c.Children[0];
            return node;
        }
    }

    /// <summary>The deepest class node on <paramref name="path"/> (null: the top level) and the names below it that are missing.</summary>
    private (ClassNodeViewModel? Node, List<string> Missing) FindClassNode(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        ClassNodeViewModel? node = null;
        var i = 0;
        for (; i < parts.Count; i++)
        {
            var siblings = node?.Children ?? Nodes;
            var next = siblings.OfType<ClassNodeViewModel>().FirstOrDefault(c => string.Equals(c.Current.Name, parts[i], StringComparison.OrdinalIgnoreCase));
            if (next is null) break;
            node = next;
        }
        return (node, parts.Skip(i).ToList());
    }

    /// <summary>Adds <paramref name="item"/> at the end of <paramref name="parent"/> (null: the top level) as a new setting.</summary>
    private SettingNodeViewModel InsertDraft(SettingItem item, ClassNodeViewModel? parent)
    {
        var siblings = parent?.Children ?? Nodes;
        var node = CreateNode(item);
        node.IsNew = true;
        node.Parent = parent;
        siblings.Add(node);
        MarkStructure(FolderOf(parent));
        TouchPackage(node);
        if (parent is not null)
        {
            parent.IsExpanded = true;
            parent.ChildrenChanged();
        }
        return node;
    }
}
