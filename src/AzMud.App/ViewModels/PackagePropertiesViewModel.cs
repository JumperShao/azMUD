using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A package's name, version and description (cMUD's <c>desc</c> table: <c>PkgName</c>, <c>Version</c>, the description).</summary>
public sealed record PackageMetadata(string Name, string Version, string Description);

/// <summary>
/// cMUD's Package Properties (Edit › Package Properties): the package's name, version and description, which can be
/// changed, and its file, place in the load order and contents. Save Changes makes the changes unsaved edits of the
/// package editor (its Save writes them to the package's file), Cancel leaves everything as it was.
/// </summary>
public sealed partial class PackagePropertiesViewModel : ViewModelBase
{
    private readonly Action<PackageMetadata> _apply;
    private readonly Action<PackageMode>? _applyMode;
    private readonly PackageMode _mode;

    internal PackagePropertiesViewModel(PackageMetadata metadata, string kind, string? file, string details, Action<PackageMetadata> apply,
        PackageMode? mode = null, string modeNote = "", Action<PackageMode>? applyMode = null)
    {
        _apply = apply;
        _applyMode = applyMode;
        _mode = mode ?? PackageMode.Auto;
        HasMode = mode is not null;
        ModeIndex = (int)_mode;
        ModeNote = modeNote;
        Name = metadata.Name;
        Version = metadata.Version;
        Description = metadata.Description;
        Kind = kind;
        File = file;
        Details = details;
    }

    /// <summary>The package's name (cMUD shows it on the package's tab; the modules inside keep their own names).</summary>
    [ObservableProperty] public partial string Name { get; set; }

    [ObservableProperty] public partial string Version { get; set; }

    [ObservableProperty] public partial string Description { get; set; }

    /// <summary>What the tab is: a shared package, the session's own settings…</summary>
    public string Kind { get; }

    /// <summary>The package's file (cMUD shows it at the bottom of the window), or null.</summary>
    public string? File { get; }

    public bool HasFile => File is not null;

    /// <summary>The load order and the contents.</summary>
    public string Details { get; }

    /// <summary>A loaded package has a cMUD compatibility mode (the session's own settings follow the preferences).</summary>
    public bool HasMode { get; }

    /// <summary>The choices of <see cref="ModeIndex"/>, in <see cref="PackageMode"/> order.</summary>
    public IReadOnlyList<string> Modes { get; } = ["Auto", "cMUD 3.34 behaviour", "azMUD behaviour"];

    /// <summary>The package's <see cref="PackageMode"/>: Auto runs a package read from a cMUD file with cMUD's bugs.</summary>
    [ObservableProperty] public partial int ModeIndex { get; set; }

    /// <summary>How Auto runs the package now, and why.</summary>
    public string ModeNote { get; }

    /// <summary>Raised when the window should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Save Changes: the edits go to the package editor, as unsaved edits of the package.</summary>
    [RelayCommand]
    private void Save()
    {
        _apply(new PackageMetadata(Name.Trim(), Version.Trim(), Description.Trim()));
        if (HasMode && (PackageMode)ModeIndex != _mode) _applyMode?.Invoke((PackageMode)ModeIndex);
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
