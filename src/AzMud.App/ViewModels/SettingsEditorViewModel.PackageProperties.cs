using System.Text;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Package;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's Package Properties and Save Package As. A package's name, version and description are its cMUD <c>desc</c>
/// row (<see cref="CmudPackageInfo"/>, kept with the package's file, <see cref="PackageExport.SourceOf"/>; the session's
/// own with the session). Changed in the properties, they are unsaved edits like any other until Save, which writes
/// them with the package. A loaded package saved under another name is loaded from the new file from then on, as cMUD's
/// Save Package As does.
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    private readonly Dictionary<ClassFolder, PackageMetadata> _packageDrafts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Shows the Package Properties window (set by the view); without it the properties are shown as text.</summary>
    public Func<PackagePropertiesViewModel, Task>? ShowPackagePropertiesWindow { get; set; }

    /// <summary>
    /// The package a tab's properties are: a loaded package's module, else the session's own package (the session's
    /// settings, its windows and modules: cMUD keeps them in the session's package file). Its key is the module, or the
    /// profile's root for the session.
    /// </summary>
    private ClassFolder PropertiesTarget(PackageTabViewModel? tab) =>
        tab is { IsLoadedPackage: true, Node: { } node } ? node.Folder : Profile.Root;

    /// <summary>The cMUD data the package's <c>desc</c> row lives in (created when asked to).</summary>
    private CmudProfileData? MetadataSource(ClassFolder target, bool create)
    {
        var profile = ReferenceEquals(target, Profile.Root) ? Profile : PackageExport.SourceOf(target);
        if (profile is null) return null;
        return create ? profile.GetCmudData() : profile.TryGetCmudData();
    }

    /// <summary>The name, version and description of a package as edited (the unsaved edits, else as saved).</summary>
    public PackageMetadata PackageMetadataOf(ClassFolder target)
    {
        if (_packageDrafts.TryGetValue(target, out var draft)) return draft;
        var info = MetadataSource(target, create: false)?.Package;
        var fallback = ReferenceEquals(target, Profile.Root) ? Profile.Name : target.Name;
        return new PackageMetadata(info?.Name is { Length: > 0 } n ? n : fallback, info?.Version ?? "", info?.Description ?? "");
    }

    /// <summary>
    /// The name a loaded package's tab shows: the package's name (cMUD's tab), which need not be its module's
    /// (renaming the package does not rename the modules in it).
    /// </summary>
    private string PackageTabName(ClassNodeViewModel node) => node.IsLoadedPackage ? PackageMetadataOf(node.Folder).Name : node.Label;

    /// <summary>The Package Properties of the selected tab, ready to show.</summary>
    public PackagePropertiesViewModel CreatePackageProperties()
    {
        var tab = SelectedPackage ?? Packages[0];
        var target = PropertiesTarget(tab);
        var session = ReferenceEquals(target, Profile.Root);
        var kind = session ? "The session's own package (its settings, windows and modules; saved with the session)"
            : "A shared package: Save writes it back to its file";
        return new PackagePropertiesViewModel(PackageMetadataOf(target), kind, session ? null : tab.File, PackageDetails(tab),
            metadata => SetPackageMetadata(target, metadata),
            session ? null : PackageCompat.ModeOf(target), session ? "" : ModeNote(target), mode => SetPackageMode(target, mode));
    }

    /// <summary>How the package runs in Auto mode, and why (Package Properties shows it under the mode).</summary>
    private static string ModeNote(ClassFolder module) =>
        PackageCompat.IsSaved(module)
            ? "Auto: azMUD behaviour, as azMUD saved this package."
            : "Auto: cMUD 3.34 behaviour (every switch on the cMUD Compatibility preferences page), as the package comes from a file azMUD has not saved. Saving it in azMUD makes it an azMUD package.";

    /// <summary>
    /// Package Properties' mode: the package's scripts run that way at once, and Save writes the mode into the package.
    /// </summary>
    public void SetPackageMode(ClassFolder target, PackageMode mode)
    {
        PackageCompat.SetMode(target, mode, Profile);
        _touchedPackages.Add(target);
        _structureDirty = true;
        UpdateDirty();
        StatusText = $"{PackageMetadataOf(target).Name} runs with {mode switch { PackageMode.Cmud => "cMUD 3.34 behaviour", PackageMode.AzMud => "azMUD behaviour", _ => "the behaviour its file decides" }}: Save writes this into the package.";
    }

    /// <summary>
    /// Package Properties' Save Changes: the name, version and description become unsaved edits of the package (none
    /// when they are as saved). The tab shows the new name.
    /// </summary>
    public void SetPackageMetadata(ClassFolder target, PackageMetadata metadata)
    {
        if (metadata.Name.Length == 0) metadata = metadata with { Name = PackageMetadataOf(target).Name };
        _packageDrafts.Remove(target);
        if (PackageMetadataOf(target) != metadata) _packageDrafts[target] = metadata;
        UpdateDirty();
        RefreshPackages();
        StatusText = _packageDrafts.ContainsKey(target) ? $"Package properties of {metadata.Name} changed: not saved yet." : "The package properties are unchanged.";
    }

    /// <summary>Save: the edited properties go into the packages' <c>desc</c> rows (then the packages are written).</summary>
    private void CommitPackageMetadata()
    {
        foreach (var (target, metadata) in _packageDrafts)
        {
            if (MetadataSource(target, create: true) is not { } data) continue;
            Apply(data, metadata);
            if (!ReferenceEquals(target, Profile.Root)) _touchedPackages.Add(target);
        }
        _packageDrafts.Clear();
    }

    /// <summary>Writes the name, version and description into the <c>desc</c> row (a new one has cMUD's defaults).</summary>
    private static void Apply(CmudProfileData data, PackageMetadata metadata)
    {
        data.Package ??= new CmudPackageInfo
        {
            PkgId = CmudInt.Of(0), Flags = CmudInt.Of(0), Version = "",
            MinVersion = CmudExportOptions.Default.DefaultVersionRange.Min, MaxVersion = CmudExportOptions.Default.DefaultVersionRange.Max,
        };
        data.Package.Name = metadata.Name;
        data.Package.Version = metadata.Version;
        data.Package.Description = metadata.Description.Length > 0 ? metadata.Description : null;
    }

    /// <summary>
    /// Edit › Package Properties: cMUD's properties screen for the selected package tab: the name, version and
    /// description to edit, the file, the load order and the contents.
    /// </summary>
    [RelayCommand]
    private async Task ShowPackageProperties()
    {
        var properties = CreatePackageProperties();
        if (ShowPackagePropertiesWindow is { } show) await show(properties);
        else if (Ask is not null) await Ask(PackageProperties(), ["Close"]);
        else StatusText = PackageProperties().ReplaceLineEndings(" · ");
    }

    /// <summary>The Package Properties of the selected package tab, as text.</summary>
    public string PackageProperties()
    {
        var tab = SelectedPackage ?? Packages[0];
        var metadata = PackageMetadataOf(PropertiesTarget(tab));
        var sb = new StringBuilder();
        sb.AppendLine($"Package: {tab.Name}");
        if (metadata.Version.Length > 0) sb.AppendLine($"Version: {metadata.Version}");
        if (metadata.Description.Length > 0) sb.AppendLine($"Description: {metadata.Description}");
        sb.AppendLine("Kind: " + tab switch
        {
            { Kind: PackageTabKind.All } => "every setting of the session and its packages",
            { Kind: PackageTabKind.Session } => "the session's own settings (saved with the session)",
            { IsLoadedPackage: true } => "a shared package (Save writes it back)",
            { Node: { } n } => n.KindName.ToLowerInvariant() + " in the session",
            _ => "",
        });
        if (tab.File is { } file) sb.AppendLine($"File: {file}");
        if (tab is { IsLoadedPackage: true, Node: { } pkg })
            sb.AppendLine("Scripts: " + (PackageCompat.RunsAsCmud(pkg.Folder) ? "cMUD 3.34 behaviour" : "azMUD behaviour")
                          + (PackageCompat.ModeOf(pkg.Folder) == PackageMode.Auto ? " (Auto)" : " (set in its properties)"));
        sb.Append(PackageDetails(tab));
        return sb.ToString();
    }

    /// <summary>The load order (a loaded package) and the contents of a tab.</summary>
    private string PackageDetails(PackageTabViewModel tab)
    {
        var nodes = tab switch
        {
            { Kind: PackageTabKind.Package or PackageTabKind.Class, Node: { } n } => [n],
            { Kind: PackageTabKind.Session } => Nodes.Where(n => !IsPackageNode(n)).ToList(),
            _ => Nodes.ToList(),
        };
        var all = Walk(nodes).ToList();
        var sb = new StringBuilder();
        if (tab.IsLoadedPackage && tab.Node is { } module && PackageLoader.Loaded(Profile).ToList() is var loaded && loaded.IndexOf(module.Folder) is var at and >= 0)
            sb.AppendLine($"Load order: {at + 1} of {loaded.Count}");
        sb.Append($"Contents: {all.Count(n => !n.IsClass)} settings in {all.Count(n => n.IsClass)} classes");
        return sb.ToString();
    }

    /// <summary>
    /// File › Save Package As: the package tab written to a new file, as a cMUD package, cMUD XML or an azMUD package. A
    /// loaded package then uses the new file, as in cMUD: the session's package list names it, and Save writes there. The
    /// session's own settings, and its windows and modules, are written out (they stay in the session).
    /// </summary>
    [RelayCommand]
    private async Task SavePackageAs()
    {
        if (PickSaveFile is null) return;
        var (name, _) = ExportTarget(selectedClass: false);
        if (SelectedPackage is { IsLoadedPackage: true, Node: { } node }) name = PackageMetadataOf(node.Folder).Name;
        var path = await PickSaveFile($"Save {name} As", AppPaths.SafeName(name) + ".pkg",
            [new FileFilter("cMUD package", "*.pkg"), XmlFilter, new FileFilter("azMUD package", "*.json")]);
        if (path is not null) SavePackageAsTo(path);
    }

    /// <summary><see cref="SavePackageAs"/> to <paramref name="path"/>. False when the file could not be written.</summary>
    public bool SavePackageAsTo(string path)
    {
        if (SelectedPackage is not { IsLoadedPackage: true, Node: { } node } tab) return ExportTo(path, selectedClass: false);
        var module = node.Folder;
        var oldFile = tab.File;
        var full = Path.GetFullPath(path);
        try
        {
            var profile = PackageExport.PackageProfile(module);
            profile.Name = PackageMetadataOf(module).Name;
            if (_packageDrafts.TryGetValue(module, out var edited)) Apply(profile.GetCmudData(), edited);
            PackageExport.WriteFile(profile, full);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = "The package could not be saved: " + ex.Message;
            return false;
        }
        module.SetExtension(PackageLoader.PackageExtension, full);
        PackageCompat.MarkSaved(module, Profile);
        PackageLoader.ReplaceEntry(Profile, module, oldFile, full, AppPaths.SessionDirectory(Profile), Library);
        _save(); // the session's package list names the new file
        RefreshPackages();
        StatusText = $"Saved {tab.Name} as {full}: the session loads it from there now" + (IsDirty ? " (Save writes the unsaved changes there)." : ".");
        return true;
    }
}
