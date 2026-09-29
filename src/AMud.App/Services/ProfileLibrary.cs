using System.Collections.ObjectModel;
using AMud.Core.Model;

namespace AMud.App.Services;

/// <summary>
/// The single in-memory set of profiles shared by the sessions dialog, running sessions and the settings editor,
/// so they all edit the same <see cref="Profile"/> instances. Persists through <see cref="IProfileStore"/>.
/// </summary>
public sealed class ProfileLibrary
{
    private readonly IProfileStore _store;

    public ProfileLibrary(IProfileStore store)
    {
        _store = store;
        Profiles = new ObservableCollection<Profile>(store.LoadAll());
        if (Profiles.Count == 0) Add(SampleProfiles.CreateDemo());
    }

    public ObservableCollection<Profile> Profiles { get; }

    public Profile Add(Profile profile)
    {
        Profiles.Add(profile);
        Save(profile);
        return profile;
    }

    public void Save(Profile profile)
    {
        try { _store.Save(profile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"aMUD: could not save profile '{profile.Name}': {ex.Message}");
        }
    }

    public void Delete(Profile profile)
    {
        Profiles.Remove(profile);
        _store.Delete(profile);
    }

    public Profile? Find(string name) =>
        Profiles.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
}
