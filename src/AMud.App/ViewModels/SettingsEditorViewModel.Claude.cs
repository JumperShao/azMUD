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
        void Walk(IEnumerable<SettingNodeViewModel> nodes, string path, string package)
        {
            foreach (var n in nodes)
            {
                if (n is ClassNodeViewModel c)
                {
                    // A top-level loaded package or module: the package of everything in it.
                    var inner = path.Length == 0 && ClaudeContextSnapshot.IsPackage(c.Folder) ? c.Current.Name : package;
                    Walk(c.Children, path.Length == 0 ? c.Current.Name : path + "/" + c.Current.Name, inner);
                }
                else
                {
                    // A copy of the setting as edited, under its node's id (an update finds the node by it).
                    var copy = n.Current.Clone(newIds: false);
                    copy.Id = n.Model.Id;
                    list.Add(ClaudeContextSnapshot.DescribeWithItem(copy, path, package));
                }
            }
        }
        Walk(Nodes, "", "");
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
    /// Apply (the Claude pane's proposal card): new settings become new settings in the tree (copies), each in its class,
    /// classes that do not exist being created (new too); a change becomes the setting's draft, and a new class moves it
    /// there; a deletion deletes it. All of it is one Undo step and nothing is saved until Save. Returns what was done.
    /// </summary>
    public string ApplyClaudeChanges(IReadOnlyList<ProposedSetting> settings)
    {
        if (settings.Count == 0) return "Nothing to apply.";
        SettingNodeViewModel? first = null;
        var topLevel = false;
        int added = 0, changed = 0, deleted = 0;
        var missing = new List<string>();
        using (UndoGroup("Claude's changes"))
        {
            foreach (var proposed in settings)
            {
                switch (proposed.Action)
                {
                    case ProposalAction.Add:
                    {
                        var (parent, absent) = FindClassNode(proposed.ClassPath);
                        SettingItem item = proposed.Item.Clone(newIds: true);
                        // The classes that are not there yet: new ones, around the setting.
                        for (var i = absent.Count - 1; i >= 0; i--)
                        {
                            var folder = new ClassFolder { Name = absent[i] };
                            folder.Add(item);
                            item = folder;
                        }
                        var node = InsertDraft(item, parent);
                        topLevel |= parent is null;
                        first ??= FirstLeaf(node);
                        added++;
                        break;
                    }
                    case ProposalAction.Update:
                    {
                        if (NodeById(proposed.TargetId) is not { } node || node.Model.GetType() != proposed.Item.GetType())
                        {
                            missing.Add(ScriptCheck.Describe(proposed.Before ?? proposed.Item));
                            break;
                        }
                        node.ApplyContent(proposed.Item); // the draft: the live setting changes on Save
                        if (PathOf(node.Parent) != proposed.ClassPath)
                        {
                            var target = EnsureClassNode(proposed.ClassPath);
                            MoveTo(node, target);
                            topLevel |= target is null;
                        }
                        first ??= node;
                        changed++;
                        break;
                    }
                    case ProposalAction.Delete:
                        if (NodeById(proposed.TargetId) is { } gone)
                        {
                            DeleteNode(gone);
                            deleted++;
                        }
                        else missing.Add(ScriptCheck.Describe(proposed.Item));
                        break;
                }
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
        var parts = new List<string>();
        if (added > 0) parts.Add($"{added} added");
        if (changed > 0) parts.Add($"{changed} changed");
        if (deleted > 0) parts.Add($"{deleted} deleted");
        var done = parts.Count == 0 ? "Nothing was applied" : $"In the package editor: {string.Join(", ", parts)}, not saved yet (Save keeps it, Undo or Revert takes it back)";
        StatusText = done + ".";
        return done + "." + (missing.Count > 0 ? $" Not found any more (changed or deleted meanwhile): {string.Join(", ", missing)}." : "");

        static SettingNodeViewModel FirstLeaf(SettingNodeViewModel node)
        {
            while (node is ClassNodeViewModel { Children.Count: > 0 } c) node = c.Children[0];
            return node;
        }
    }

    /// <summary>The node of the setting with this id (its live setting's, or a new one's), or null.</summary>
    private SettingNodeViewModel? NodeById(string? id) =>
        id is null ? null : AllNodes().FirstOrDefault(n => n.Model.Id == id);

    /// <summary>The class node of <paramref name="path"/>, creating the classes that are missing (as new ones); null: the top level.</summary>
    private ClassNodeViewModel? EnsureClassNode(string path)
    {
        var (node, absent) = FindClassNode(path);
        foreach (var name in absent) node = (ClassNodeViewModel)InsertDraft(new ClassFolder { Name = name }, node);
        return node;
    }

    /// <summary>New settings only (see <see cref="ApplyClaudeChanges"/>); how many were added.</summary>
    public int AddClaudeDrafts(IReadOnlyList<ProposedSetting> settings)
    {
        ApplyClaudeChanges(settings);
        return settings.Count(s => s.Action == ProposalAction.Add);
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
