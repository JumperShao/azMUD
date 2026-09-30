using System.Collections.ObjectModel;
using AMud.App.Services;
using AMud.App.Session;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>The zMUD-style character / session list: pick, add, edit, delete and connect profiles.</summary>
public sealed partial class SessionsViewModel : ViewModelBase
{
    private readonly ProfileLibrary _library;

    public SessionsViewModel(ProfileLibrary library, Profile? current = null)
    {
        _library = library;
        Profiles = new ObservableCollection<ProfileItemViewModel>(library.Profiles.Select(p => new ProfileItemViewModel(p, library.Credentials, this)));
        SelectedProfile = Profiles.FirstOrDefault(p => ReferenceEquals(p.Profile, current)) ?? Profiles.FirstOrDefault();
    }

    public ObservableCollection<ProfileItemViewModel> Profiles { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand), nameof(DeleteCommand), nameof(DuplicateCommand))]
    public partial ProfileItemViewModel? SelectedProfile { get; set; }

    public bool HasSelection => SelectedProfile is not null;

    /// <summary>Raised when the dialog should close; the argument is the profile to connect to (or null).</summary>
    public event Action<Profile?>? CloseRequested;

    /// <summary>Asks for a file to open (title, filters); set by the view.</summary>
    public Func<string, IReadOnlyList<FileFilter>, Task<string?>>? PickFile { get; set; }

    /// <summary>What the last import did (shown under the list).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string StatusText { get; set; } = "";

    public bool HasStatus => StatusText.Length > 0;

    /// <summary>
    /// Import cMUD Sessions…: reads cMUD's global session list (<c>sessions.db</c>) and adds a session for every entry
    /// not in the list yet (host, port, character; a saved password goes to the credential store).
    /// </summary>
    [RelayCommand]
    private async Task ImportSessions()
    {
        if (PickFile is null) return;
        var path = await PickFile("Import cMUD sessions (sessions.db)", [new FileFilter("cMUD session list", "sessions.db", "*.db"), new FileFilter("All files", "*")]);
        if (path is not null) ImportSessionsFrom(path);
    }

    /// <summary>Imports the sessions of a cMUD <c>sessions.db</c>; returns how many were added.</summary>
    public int ImportSessionsFrom(string path)
    {
        IReadOnlyList<CmudSessionEntry> entries;
        try { entries = CmudSessionList.Read(path); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = $"Import failed: {ex.Message}";
            return 0;
        }
        var added = CmudSessionList.Import(entries, _library);
        foreach (var profile in added) Profiles.Add(new ProfileItemViewModel(profile, _library.Credentials, this));
        if (added.Count > 0) SelectedProfile = Profiles.First(p => ReferenceEquals(p.Profile, added[0]));
        var skipped = entries.Count - added.Count;
        StatusText = $"Imported {added.Count} session{(added.Count == 1 ? "" : "s")} from {Path.GetFileName(path)}"
                     + (skipped > 0 ? $" ({skipped} already in the list)." : ".");
        return added.Count;
    }

    [RelayCommand]
    private void Add()
    {
        var item = new ProfileItemViewModel(_library.Add(new Profile { Name = "New Session", Host = "", Port = 23 }), _library.Credentials, this);
        Profiles.Add(item);
        SelectedProfile = item;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate()
    {
        if (SelectedProfile is not { } source) return;
        var src = source.Profile;
        var copy = new Profile
        {
            Name = src.Name + " (copy)",
            Host = src.Host,
            Port = src.Port,
            Encoding = src.Encoding,
            Character = src.Character,
            MapFile = src.MapFile,
        };
        foreach (var key in new[] { PackageLoader.OptionKey, AutoLogin.OptionKey })
            if (src.Options.TryGetValue(key, out var value)) copy.Options[key] = value;
        var item = new ProfileItemViewModel(_library.Add(copy), _library.Credentials, this);
        Profiles.Add(item);
        SelectedProfile = item;
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete()
    {
        if (SelectedProfile is not { } item) return;
        var index = Profiles.IndexOf(item);
        _library.Delete(item.Profile);
        Profiles.Remove(item);
        SelectedProfile = Profiles.Count == 0 ? null : Profiles[Math.Min(index, Profiles.Count - 1)];
    }

    private bool CanConnect() => SelectedProfile is { Host.Length: > 0 };

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private void Connect()
    {
        SaveChanges();
        CloseRequested?.Invoke(SelectedProfile?.Profile);
    }

    [RelayCommand]
    private void Close()
    {
        SaveChanges();
        CloseRequested?.Invoke(null);
    }

    /// <summary>Persists every profile edited in the dialog.</summary>
    public void SaveChanges()
    {
        foreach (var item in Profiles.Where(p => p.IsDirty))
        {
            _library.Save(item.Profile);
            item.IsDirty = false;
        }
    }

    partial void OnSelectedProfileChanged(ProfileItemViewModel? oldValue, ProfileItemViewModel? newValue)
    {
        if (oldValue is not null) oldValue.PropertyChanged -= OnItemChanged;
        if (newValue is not null) newValue.PropertyChanged += OnItemChanged;
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProfileItemViewModel.Host)) ConnectCommand.NotifyCanExecuteChanged();
    }
}

/// <summary>Editable wrapper around a <see cref="Profile"/>'s connection details (writes through).</summary>
public sealed partial class ProfileItemViewModel(Profile profile, ICredentialStore? credentials = null, SessionsViewModel? owner = null) : ViewModelBase
{
    public Profile Profile { get; } = profile;

    /// <summary>The character's password (kept in the credential store when <see cref="SavePassword"/> is on).</summary>
    public string? Password
    {
        get => Profile.Password;
        set { if (SetProperty(Profile.Password, string.IsNullOrEmpty(value) ? null : value, Profile, (p, v) => p.Password = v)) IsDirty = true; }
    }

    /// <summary>Save the password (in the macOS Keychain, the Windows Credential Manager or the Secret Service).</summary>
    public bool SavePassword
    {
        get => Profile.SavePassword && CanSavePassword;
        set { if (SetProperty(Profile.SavePassword, value, Profile, (p, v) => p.SavePassword = v)) IsDirty = true; }
    }

    /// <summary>The platform has a credential store; otherwise passwords are only kept while aMUD runs.</summary>
    public bool CanSavePassword => credentials?.IsAvailable == true;

    public string SavePasswordText => CanSavePassword ? $"Save the password in the {credentials!.Name}" : "Passwords cannot be saved (no password store on this system)";

    /// <summary>Send the character name and password when the MUD asks for them after connecting.</summary>
    public bool AutoLogin
    {
        get => Profile.Options.TryGetValue(Session.AutoLogin.OptionKey, out var v) && v is "1" or "true";
        set
        {
            if (value == AutoLogin) return;
            if (value) Profile.Options[Session.AutoLogin.OptionKey] = "1";
            else Profile.Options.Remove(Session.AutoLogin.OptionKey);
            IsDirty = true;
            OnPropertyChanged();
        }
    }

    private ObservableCollection<PackageItemViewModel>? _packages;

    /// <summary>The extra package files the session loads (#LOAD, cMUD's package list).</summary>
    public ObservableCollection<PackageItemViewModel> Packages =>
        _packages ??= new(PackageLoader.GetPaths(Profile).Select(p => new PackageItemViewModel(p, RemovePackage)));

    public bool HasPackages => Packages.Count > 0;

    /// <summary>Packages › Add…: asks for another package file.</summary>
    [RelayCommand]
    private async Task AddPackageFile()
    {
        if (owner?.PickFile is not { } pick) return;
        var path = await pick("Add a package", [new FileFilter("cMUD packages", "*.pkg", "*.xml"), new FileFilter("All files", "*")]);
        if (path is not null) AddPackage(path);
    }

    public void AddPackage(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
        if (Packages.Any(p => string.Equals(p.Path, full, StringComparison.OrdinalIgnoreCase))) return;
        Packages.Add(new PackageItemViewModel(full, RemovePackage));
        SyncPackages();
    }

    public void RemovePackage(string path)
    {
        if (Packages.FirstOrDefault(p => p.Path == path) is { } item && Packages.Remove(item)) SyncPackages();
    }

    private void SyncPackages()
    {
        PackageLoader.SetPaths(Profile, Packages.Select(p => p.Path));
        IsDirty = true;
        OnPropertyChanged(nameof(HasPackages));
    }

    public bool IsDirty { get; set; }

    public string Name
    {
        get => Profile.Name;
        set { if (SetProperty(Profile.Name, value, Profile, (p, v) => p.Name = v)) IsDirty = true; }
    }

    public string Host
    {
        get => Profile.Host;
        set { if (SetProperty(Profile.Host, value.Trim(), Profile, (p, v) => p.Host = v)) Touch(); }
    }

    public decimal? Port
    {
        get => Profile.Port;
        set { if (SetProperty(Profile.Port, (int)Math.Clamp(value ?? 23, 1, 65535), Profile, (p, v) => p.Port = v)) Touch(); }
    }

    public string Encoding
    {
        get => Profile.Encoding;
        set { if (SetProperty(Profile.Encoding, value, Profile, (p, v) => p.Encoding = v)) IsDirty = true; }
    }

    public string? Character
    {
        get => Profile.Character;
        set { if (SetProperty(Profile.Character, value, Profile, (p, v) => p.Character = v)) IsDirty = true; }
    }

    public string? MapFile
    {
        get => Profile.MapFile;
        set { if (SetProperty(Profile.MapFile, value, Profile, (p, v) => p.MapFile = v)) IsDirty = true; }
    }

    public string Address => Profile.Host.Length == 0 ? "(no host)" : $"{Profile.Host}:{Profile.Port}";

    public int SettingCount => Profile.Root.Descendants().Count();

    public static IReadOnlyList<string> Encodings { get; } = ["utf-8", "iso-8859-1", "windows-1252", "ascii", "cp437"];

    private void Touch()
    {
        IsDirty = true;
        OnPropertyChanged(nameof(Address));
    }
}

/// <summary>A package file of a session (the sessions dialog's Packages list).</summary>
public sealed partial class PackageItemViewModel(string path, Action<string> remove) : ViewModelBase
{
    public string Path { get; } = path;

    public string Name => System.IO.Path.GetFileName(Path);

    [RelayCommand]
    private void Remove() => remove(Path);
}
