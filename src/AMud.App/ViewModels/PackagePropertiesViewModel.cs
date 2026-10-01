using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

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

    internal PackagePropertiesViewModel(PackageMetadata metadata, string kind, string? file, string details, Action<PackageMetadata> apply)
    {
        _apply = apply;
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

    /// <summary>Raised when the window should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Save Changes: the edits go to the package editor, as unsaved edits of the package.</summary>
    [RelayCommand]
    private void Save()
    {
        _apply(new PackageMetadata(Name.Trim(), Version.Trim(), Description.Trim()));
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
