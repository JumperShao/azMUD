using System.Runtime.CompilerServices;
using AMud.Core.Model;
using AMud.Import.Native;

namespace AMud.App.Services;

/// <summary>Persistence for session profiles.</summary>
public interface IProfileStore
{
    IReadOnlyList<Profile> LoadAll();

    void Save(Profile profile);

    void Delete(Profile profile);
}

/// <summary>
/// Stores each profile as <c>&lt;name&gt;.amud.json</c> (the native AMud.Import format, which also carries imported
/// cMUD data) under <see cref="AppPaths.ProfilesDirectory"/>. Renaming a profile moves its file.
/// </summary>
public sealed class NativeProfileStore(string directory) : IProfileStore
{
    private readonly ProfileStore _store = new(directory);
    private readonly ConditionalWeakTable<Profile, string> _stems = new();

    public NativeProfileStore() : this(AppPaths.ProfilesDirectory) { }

    public IReadOnlyList<Profile> LoadAll()
    {
        var result = new List<Profile>();
        foreach (var stem in _store.List())
        {
            try
            {
                var profile = _store.Load(stem);
                _stems.AddOrUpdate(profile, stem);
                result.Add(profile);
            }
            catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException or UnauthorizedAccessException
                                           or System.Text.Json.JsonException or AMud.Import.SettingsImportException)
            {
                System.Diagnostics.Trace.WriteLine($"aMUD: skipping unreadable profile {stem}: {ex.Message}");
            }
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    public void Save(Profile profile)
    {
        var stem = ProfileStore.ToFileStem(profile.Name);
        if (_stems.TryGetValue(profile, out var old) && !string.Equals(old, stem, StringComparison.OrdinalIgnoreCase))
            _store.Delete(old);
        _store.Save(profile, stem);
        _stems.AddOrUpdate(profile, stem);
    }

    public void Delete(Profile profile)
    {
        _store.Delete(_stems.TryGetValue(profile, out var stem) ? stem : ProfileStore.ToFileStem(profile.Name));
        _stems.Remove(profile);
    }
}
