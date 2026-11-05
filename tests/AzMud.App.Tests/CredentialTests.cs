using AzMud.App.Services;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;

namespace AzMud.App.Tests;

/// <summary>Saved passwords (credential stores, never in the profile files), the sessions dialog, and cMUD's sessions.db import (auto-login: <see cref="AutoLogTests"/>).</summary>
public class CredentialTests
{
    [Fact]
    public void Passwords_GoToTheCredentialStore_NotTheProfileFile()
    {
        using var dir = new TempDir();
        var credentials = new MemoryCredentialStore();
        var store = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials);
        var profile = new Profile { Name = "Hero", Host = "mud.example", Character = "Frodo", Password = "s3cret!", SavePassword = true };
        store.Save(profile);
        Assert.Equal("s3cret!", profile.Password); // kept in memory
        var id = profile.Options[CredentialProfileStore.CredentialIdKey];
        Assert.Equal("s3cret!", credentials.Secrets[id]);
        var json = File.ReadAllText(Directory.GetFiles(dir.Path, "*", SearchOption.AllDirectories).Single());
        Assert.DoesNotContain("s3cret!", json);

        var reopened = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials);
        var loaded = reopened.LoadAll().Single();
        Assert.Null(loaded.Password); // not read at load: only when needed
        Assert.True(CredentialProfileStore.HasStoredPassword(loaded));
        Assert.Equal("s3cret!", reopened.EnsurePassword(loaded));
        Assert.Equal("s3cret!", loaded.Password);
        Assert.True(loaded.SavePassword);

        // Turning "save password" off deletes it from the store.
        loaded.SavePassword = false;
        new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).Save(loaded);
        Assert.Empty(credentials.Secrets);
        var again = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials);
        var reloaded = again.LoadAll().Single();
        Assert.Null(again.EnsurePassword(reloaded));
    }

    /// <summary>Counts reads and writes, like a Keychain that asks the user each time.</summary>
    private sealed class CountingCredentialStore : ICredentialStore
    {
        public readonly MemoryCredentialStore Inner = new();
        public int Gets, Sets, Deletes;
        public bool IsAvailable => true;
        public string Name => "counting";
        public string? Get(string id) { Gets++; return Inner.Get(id); }
        public bool Set(string id, string secret) { Sets++; return Inner.Set(id, secret); }
        public void Delete(string id) { Deletes++; Inner.Delete(id); }
        public bool LastReadDenied => Inner.LastReadDenied;
    }

    [Fact]
    public void Loading_ReadsNoPasswords_AndSaving_WritesOnlyChanges()
    {
        using var dir = new TempDir();
        var counting = new CountingCredentialStore();
        var first = new CredentialProfileStore(new NativeProfileStore(dir.Path), counting);
        var profile = new Profile { Name = "Hero", Host = "h", Password = "pw", SavePassword = true };
        first.Save(profile);
        first.Save(profile); // background saves: nothing changed, no second write
        first.Save(profile);
        Assert.Equal(1, counting.Sets);

        var store = new CredentialProfileStore(new NativeProfileStore(dir.Path), counting);
        var loaded = store.LoadAll().Single();
        Assert.Equal(0, counting.Gets); // startup reads nothing

        loaded.Host = "h2";
        store.Save(loaded); // an unread password is left alone: neither written nor deleted
        Assert.Equal(1, counting.Sets);
        Assert.Equal(0, counting.Deletes);
        Assert.Equal("pw", counting.Inner.Get(loaded.Options[CredentialProfileStore.CredentialIdKey]));

        Assert.Equal("pw", store.EnsurePassword(loaded));
        Assert.Equal("pw", store.EnsurePassword(loaded)); // read once
        Assert.Equal(1, counting.Gets);
        store.Save(loaded);
        Assert.Equal(1, counting.Sets); // unchanged after reading

        loaded.Password = "new";
        store.Save(loaded);
        Assert.Equal(2, counting.Sets);
        loaded.Password = null; // cleared after it was known: deleted
        store.Save(loaded);
        Assert.Equal(1, counting.Deletes);
    }

    [Fact]
    public void A_denied_Keychain_read_is_not_asked_again_and_never_deletes_the_saved_password()
    {
        using var dir = new TempDir();
        var counting = new CountingCredentialStore();
        var writer = new CredentialProfileStore(new NativeProfileStore(dir.Path), counting);
        writer.Save(new Profile { Name = "One", Host = "h", Password = "pw1", SavePassword = true });
        writer.Save(new Profile { Name = "Two", Host = "h", Password = "pw2", SavePassword = true });

        // A later build the Keychain does not trust: the user denies its prompt.
        var store = new CredentialProfileStore(new NativeProfileStore(dir.Path), counting);
        var profiles = store.LoadAll().OrderBy(p => p.Name).ToList();
        var (one, two) = (profiles[0], profiles[1]);
        var oldId = one.Options[CredentialProfileStore.CredentialIdKey];
        counting.Inner.Denied.UnionWith(counting.Inner.Secrets.Keys);
        var gets = counting.Gets;

        Assert.Null(store.EnsurePassword(one));
        Assert.True(store.IsPasswordUnreadable(one));
        Assert.True(store.ReadDenied);
        Assert.Null(store.EnsurePassword(two)); // not asked again this run
        Assert.Null(store.EnsurePassword(one));
        Assert.Equal(gets + 1, counting.Gets);
        Assert.True(store.IsPasswordUnreadable(two));

        // Background saves leave the unread passwords alone.
        store.Save(one);
        store.Save(two);
        Assert.Equal(0, counting.Deletes);
        Assert.Equal(oldId, one.Options[CredentialProfileStore.CredentialIdKey]);

        // Typed again: saved as a new entry (the old one is not touched, changing it would ask again).
        var sets = counting.Sets;
        one.Password = "again";
        store.Save(one);
        Assert.Equal(sets + 1, counting.Sets);
        var newId = one.Options[CredentialProfileStore.CredentialIdKey];
        Assert.NotEqual(oldId, newId);
        Assert.Equal("again", counting.Inner.Secrets[newId]);
        Assert.False(store.IsPasswordUnreadable(one));
        Assert.Equal(0, counting.Deletes);

        // Saving turned off for an unreadable one: the id is forgotten, nothing is deleted.
        two.SavePassword = false;
        store.Save(two);
        Assert.False(two.Options.ContainsKey(CredentialProfileStore.CredentialIdKey));
        Assert.Equal(0, counting.Deletes);
    }

    [Fact]
    public void PlainTextPasswordsOfOlderFiles_MoveToTheStore_OrAreDropped()
    {
        using var dir = new TempDir();
        // An older azMUD wrote the password into the file.
        new NativeProfileStore(dir.Path).Save(new Profile { Name = "Old", Host = "h", Password = "legacy", SavePassword = true });
        Assert.Contains("legacy", File.ReadAllText(Directory.GetFiles(dir.Path, "*", SearchOption.AllDirectories).Single()));

        var credentials = new MemoryCredentialStore();
        var profile = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).LoadAll().Single();
        Assert.Equal("legacy", profile.Password);
        Assert.Equal("legacy", Assert.Single(credentials.Secrets).Value);
        Assert.DoesNotContain("legacy", File.ReadAllText(Directory.GetFiles(dir.Path, "*", SearchOption.AllDirectories).Single()));

        // Without a credential store the password is not saved anywhere.
        using var dir2 = new TempDir();
        var none = new CredentialProfileStore(new NativeProfileStore(dir2.Path), new UnavailableCredentialStore());
        none.Save(new Profile { Name = "NoStore", Host = "h", Password = "pw", SavePassword = true });
        Assert.DoesNotContain("pw\"", File.ReadAllText(Directory.GetFiles(dir2.Path, "*", SearchOption.AllDirectories).Single()));
        Assert.Null(none.LoadAll().Single().Password);
    }

    [Fact]
    public void Keychain_RoundTrip()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");
        var store = new KeychainCredentialStore("azMUD-test-" + Guid.NewGuid().ToString("N"));
        const string key = "roundtrip";
        try
        {
            if (!store.Set(key, "first pässword"))
                Assert.Skip($"the keychain is not available here (OSStatus {store.LastStatus})");
            Assert.Equal("first pässword", store.Get(key));
            Assert.True(store.Set(key, "second"));
            Assert.Equal("second", store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
        Assert.Null(store.Get(key));
        Assert.True(store.LastWasNotFound);
    }

    [AvaloniaFact]
    public void SessionsDialog_EditsPasswordAndAutoLogin_AndShowsThePackages()
    {
        var credentials = new MemoryCredentialStore();
        var library = new ProfileLibrary(new CredentialProfileStore(new MemoryProfileStore(), credentials));
        var vm = new SessionsViewModel(library);
        var item = vm.SelectedProfile!;
        Assert.True(item.CanSavePassword);
        item.Password = "pw";
        item.SavePassword = true;
        Assert.True(item.AutoLogin); // on unless turned off, as in cMUD
        item.AutoLogin = false;
        PackageLoader.SetPaths(item.Profile, ["combat"]); // packages are managed in the package editor
        Assert.Null(item.Profile.Password); // a draft until Save
        vm.SaveCommand.Execute(null);
        Assert.Equal("0", item.Profile.Options[AutoLog.OptionKey]);
        item.AutoLogin = true;
        vm.SaveChanges();
        Assert.True(item.Profile.SavePassword);
        Assert.Equal("1", item.Profile.Options[AutoLog.OptionKey]);
        Assert.Equal("combat", Assert.Single(PackageLoader.GetPaths(item.Profile))); // saving the session keeps the list
        Assert.Contains("combat", item.PackagesSummary);
        Assert.Equal("pw", Assert.Single(credentials.Secrets).Value);

        var noStore = new SessionsViewModel(new ProfileLibrary(new CredentialProfileStore(new MemoryProfileStore(), new UnavailableCredentialStore())));
        Assert.False(noStore.SelectedProfile!.CanSavePassword);
        Assert.False(noStore.SelectedProfile.SavePassword);
    }

    private static string CreateSessionsDb(string path)
    {
        using (var c = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE Sessions (ID INTEGER PRIMARY KEY, Title TEXT, HostName TEXT, Port INTEGER, CharName TEXT, Pass TEXT, Directory TEXT);
                INSERT INTO Sessions (Title, HostName, Port, CharName, Pass, Directory) VALUES
                  ('Aardwolf', 'aardmud.org', 4000, 'Zugg', 'secret', 'aardwolf'),
                  ('Discworld', 'discworld.starturtle.net', 4242, NULL, NULL, 'discworld'),
                  ('Broken', '', 23, NULL, NULL, NULL);
                CREATE TABLE Other (Something TEXT);
                """;
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        return path;
    }

    [Fact]
    public void SessionsDb_IsRead_Heuristically()
    {
        using var dir = new TempDir();
        var entries = CmudSessionList.Read(CreateSessionsDb(dir.File("sessions.db")));
        Assert.Equal(2, entries.Count);
        Assert.Equal(new CmudSessionEntry("Aardwolf", "aardmud.org", 4000, "Zugg", "secret", "aardwolf"), entries[0]);
        Assert.Equal("Discworld", entries[1].Name);
        Assert.Equal(4242, entries[1].Port);
        Assert.Null(entries[1].Character);

        File.WriteAllText(dir.File("bad.db"), "not sqlite");
        Assert.Throws<InvalidDataException>(() => CmudSessionList.Read(dir.File("bad.db")));
    }

    [AvaloniaFact]
    public void SessionsDialog_ImportsSessionsDb()
    {
        using var dir = new TempDir();
        var db = CreateSessionsDb(dir.File("sessions.db"));
        var credentials = new MemoryCredentialStore();
        var library = new ProfileLibrary(new CredentialProfileStore(new MemoryProfileStore(), credentials));
        library.Add(new Profile { Name = "Discworld", Host = "old.host" });
        var vm = new SessionsViewModel(library);
        Assert.Equal(1, vm.ImportSessionsFrom(db));
        Assert.Equal("Imported 1 session from sessions.db (1 already in the list).", vm.StatusText);
        var aard = library.Find("Aardwolf")!;
        Assert.Equal(("aardmud.org", 4000, "Zugg"), (aard.Host, aard.Port, aard.Character));
        Assert.Equal("secret", aard.Password);
        Assert.Equal("secret", Assert.Single(credentials.Secrets).Value); // saved in the store, not the file
        Assert.Equal("old.host", library.Find("Discworld")!.Host); // existing sessions are left alone
        Assert.Same(aard, vm.SelectedProfile!.Profile);

        Assert.Equal(0, vm.ImportSessionsFrom(dir.File("missing.db")));
        Assert.StartsWith("Import failed", vm.StatusText);
    }
}
