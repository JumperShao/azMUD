using System.Collections.ObjectModel;
using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>The formats File › Export Settings writes: cMUD's two.</summary>
public enum ExportFormat
{
    /// <summary>A cMUD 3 package (<c>.pkg</c>, SQLite 3), the format cMUD opens and loads.</summary>
    Package,

    /// <summary>cMUD XML (<c>.xml</c>): what cMUD's editor copies, pastes and imports.</summary>
    Xml,
}

/// <summary>An entry of the format list.</summary>
public sealed record ExportFormatChoice(ExportFormat Format, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One thing File › Export Settings can include: the session's own settings, or a loaded package.</summary>
public sealed partial class ExportChoiceViewModel(string name, string detail, ClassFolder? package) : ViewModelBase
{
    public string Name { get; } = name;

    public string Detail { get; } = detail;

    /// <summary>The loaded package's module; null for the session's own settings.</summary>
    public ClassFolder? Package { get; } = package;

    public bool IsSession => Package is null;

    [ObservableProperty] public partial bool IsChecked { get; set; }
}

/// <summary>
/// File › Export Settings: writes the session's settings and/or its loaded packages as a cMUD package (<c>.pkg</c>) or
/// cMUD XML, with AzMud.Import's lossless writers (<see cref="PackageExport.BuildExport"/>), so the settings can be taken
/// back to cMUD. A package exported on its own is written as that package (its name, version and original rows);
/// several parts become one file with each package as a module, in the order listed.
/// </summary>
public sealed partial class ExportSettingsViewModel : ViewModelBase
{
    private readonly Profile _profile;

    public ExportSettingsViewModel(Profile profile)
    {
        _profile = profile;
        Choices.Add(new ExportChoiceViewModel(profile.Name.Length > 0 ? profile.Name : "Session",
            $"The session's own settings ({Count(profile.Root.Children.Where(i => !i.Transient && !PackageExport.IsLoadedPackage(i)))})",
            null) { IsChecked = true });
        foreach (var module in PackageLoader.Loaded(profile))
            Choices.Add(new ExportChoiceViewModel(module.Name,
                $"Package ({Count(module.Children)}) · {Path.GetFileName(module.GetExtension(PackageLoader.PackageExtension))}", module));
        foreach (var c in Choices) c.PropertyChanged += (_, _) => ExportCommand.NotifyCanExecuteChanged();
    }

    public string Title => $"Export Settings — {(_profile.Name.Length > 0 ? _profile.Name : "Session")}";

    /// <summary>What can be exported, in export order (the session first, then the packages in load order).</summary>
    public ObservableCollection<ExportChoiceViewModel> Choices { get; } = [];

    [ObservableProperty] public partial ExportChoiceViewModel? SelectedChoice { get; set; }

    public IReadOnlyList<ExportFormatChoice> Formats { get; } =
        [new(ExportFormat.Package, "cMUD package (.pkg)"), new(ExportFormat.Xml, "cMUD XML (.xml)")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormatNote), nameof(SelectedFormat))]
    public partial ExportFormat Format { get; set; } = ExportFormat.Package;

    /// <summary>The format list's selection (<see cref="Format"/>).</summary>
    public ExportFormatChoice SelectedFormat
    {
        get => Formats.First(f => f.Format == Format);
        set
        {
            if (value is not null) Format = value.Format;
        }
    }

    public string FormatNote => Format == ExportFormat.Package
        ? "A cMUD 3 package (.pkg): open it in cMUD's Package Editor or load it into a session."
        : "cMUD XML (.xml): import it in cMUD, or paste it into cMUD's Package Editor.";

    /// <summary>What Export, failures and warnings report.</summary>
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    /// <summary>The file written last.</summary>
    public string? ExportedPath { get; private set; }

    /// <summary>Asks where to save (title, suggested name, filters); set by the view.</summary>
    public Func<string, string, IReadOnlyList<FileFilter>, Task<string?>>? PickSaveFile { get; set; }

    public event EventHandler? CloseRequested;

    public bool CanExport() => Choices.Any(c => c.IsChecked);

    /// <summary>The file name Export proposes: the single package's name, else the session's.</summary>
    public string SuggestedFileName
    {
        get
        {
            var picked = Choices.Where(c => c.IsChecked).ToList();
            var name = picked is [{ Package: not null } one] ? one.Name : _profile.Name.Length > 0 ? _profile.Name : "settings";
            foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            return name + (Format == ExportFormat.Xml ? ".xml" : ".pkg");
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task Export()
    {
        if (PickSaveFile is null) return;
        var filters = Format == ExportFormat.Xml
            ? new[] { new FileFilter("cMUD XML", "*.xml") }
            : [new FileFilter("cMUD package", "*.pkg")];
        var path = await PickSaveFile("Export Settings", SuggestedFileName, filters);
        if (path is null) return;
        if (ExportTo(path)) CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Moves the selected package up the export order.</summary>
    [RelayCommand]
    private void MoveUp() => Move(-1);

    [RelayCommand]
    private void MoveDown() => Move(+1);

    private void Move(int delta)
    {
        if (SelectedChoice is not { IsSession: false } choice) return;
        var i = Choices.IndexOf(choice);
        var j = i + delta;
        if (j < 1 || j >= Choices.Count) return; // the session stays first
        Choices.Move(i, j);
    }

    /// <summary>
    /// Writes the checked parts to <paramref name="path"/> in <see cref="Format"/> (the extension is added or corrected).
    /// Returns false (with <see cref="StatusText"/>) when nothing is checked or the file cannot be written.
    /// </summary>
    public bool ExportTo(string path)
    {
        var picked = Choices.Where(c => c.IsChecked).ToList();
        if (picked.Count == 0)
        {
            StatusText = "Choose what to export.";
            return false;
        }
        var ext = Format == ExportFormat.Xml ? ".xml" : ".pkg";
        if (!string.Equals(Path.GetExtension(path), ext, StringComparison.OrdinalIgnoreCase)) path += ext;
        try
        {
            var export = PackageExport.BuildExport(_profile, picked.Any(c => c.IsSession),
                picked.Where(c => c.Package is not null).Select(c => c.Package!).ToList());
            var warnings = PackageExport.WriteFile(export, path);
            ExportedPath = path;
            var what = string.Join(", ", picked.Select(c => c.Name));
            StatusText = $"Exported {what} to {path}" + (warnings.Count > 0 ? $" ({warnings.Count} warning{(warnings.Count == 1 ? "" : "s")}: {warnings[0].Message})" : ".");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = "Export failed: " + ex.Message;
            return false;
        }
    }

    private static string Count(IEnumerable<SettingItem> items)
    {
        var n = items.Sum(i => i is ClassFolder f ? f.Descendants().Count(d => d is not ClassFolder) : 1);
        return n == 1 ? "1 setting" : $"{n} settings";
    }
}
