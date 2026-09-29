using System.Collections.ObjectModel;
using AMud.App.Services;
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
        Profiles = new ObservableCollection<ProfileItemViewModel>(library.Profiles.Select(p => new ProfileItemViewModel(p)));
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

    [RelayCommand]
    private void Add()
    {
        var item = new ProfileItemViewModel(_library.Add(new Profile { Name = "New Session", Host = "", Port = 23 }));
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
        var item = new ProfileItemViewModel(_library.Add(copy));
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
public sealed partial class ProfileItemViewModel(Profile profile) : ViewModelBase
{
    public Profile Profile { get; } = profile;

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
