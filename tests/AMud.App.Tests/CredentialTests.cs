using AMud.App.Services;
using AMud.App.Session;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.Core.Model;
using Avalonia.Headless.XUnit;
using Microsoft.Data.Sqlite;

namespace AMud.App.Tests;

/// <summary>Saved passwords (credential stores, never in the profile files), auto-login, and cMUD's sessions.db import.</summary>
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
        var json = File.ReadAllText(Directory.GetFiles(dir.Path).Single());
        Assert.DoesNotContain("s3cret!", json);

        var loaded = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).LoadAll().Single();
        Assert.Equal("s3cret!", loaded.Password);
        Assert.True(loaded.SavePassword);

        // Turning "save password" off deletes it from the store.
        loaded.SavePassword = false;
        new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).Save(loaded);
        Assert.Empty(credentials.Secrets);
        Assert.Null(new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).LoadAll().Single().Password);
    }

    [Fact]
    public void PlainTextPasswordsOfOlderFiles_MoveToTheStore_OrAreDropped()
    {
        using var dir = new TempDir();
        // An older aMUD wrote the password into the file.
        new NativeProfileStore(dir.Path).Save(new Profile { Name = "Old", Host = "h", Password = "legacy", SavePassword = true });
        Assert.Contains("legacy", File.ReadAllText(Directory.GetFiles(dir.Path).Single()));

        var credentials = new MemoryCredentialStore();
        var profile = new CredentialProfileStore(new NativeProfileStore(dir.Path), credentials).LoadAll().Single();
        Assert.Equal("legacy", profile.Password);
        Assert.Equal("legacy", Assert.Single(credentials.Secrets).Value);
        Assert.DoesNotContain("legacy", File.ReadAllText(Directory.GetFiles(dir.Path).Single()));

        // Without a credential store the password is not saved anywhere.
        using var dir2 = new TempDir();
        var none = new CredentialProfileStore(new NativeProfileStore(dir2.Path), new UnavailableCredentialStore());
        none.Save(new Profile { Name = "NoStore", Host = "h", Password = "pw", SavePassword = true });
        Assert.DoesNotContain("pw\"", File.ReadAllText(Directory.GetFiles(dir2.Path).Single()));
        Assert.Null(none.LoadAll().Single().Password);
    }

    [Fact]
    public void Keychain_RoundTrip()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS only");
        var store = new KeychainCredentialStore("aMUD-test-" + Guid.NewGuid().ToString("N"));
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
    public async Task AutoLogin_SendsTheCharacterAndPassword_WhenAsked()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Auto", p =>
        {
            p.Character = "Frodo";
            p.Password = "ring";
            p.Options[AutoLogin.OptionKey] = "1";
        });
        var login = s.Client!.AutoLogin!;
        h.ServerSend(s, "Welcome to the test MUD!\r\nBy what name do you wish to be known? ");
        await h.WaitSent(s, "Frodo\r\n");
        Assert.True(login.NameSent);
        Assert.DoesNotContain("ring", h.Sent(s));
        // IAC WILL ECHO (password mode) then the prompt.
        h.ServerSend(s, [255, 251, 1, .. "Password: "u8.ToArray()]);
        await h.WaitSent(s, "ring\r\n");
        Assert.True(login.PasswordSent);
        // Nothing is sent a second time.
        h.ServerSend(s, [255, 252, 1, .. "\r\nName: "u8.ToArray()]);
        await Task.Delay(400);
        Ui.Drain();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(h.Sent(s), "Frodo"));
    }

    [AvaloniaFact]
    public async Task AutoLogin_IsOffUnlessConfigured_AndStopsAfterFiveCommands()
    {
        await using var h = TransportHarness.Create();
        var off = await h.ConnectAsync("Manual", p => p.Character = "Sam");
        h.ServerSend(off, "Login: ");
        await Task.Delay(400);
        Ui.Drain();
        Assert.DoesNotContain("Sam", h.Sent(off));

        var on = await h.ConnectAsync("Late", p =>
        {
            p.Character = "Pippin";
            p.Options[AutoLogin.OptionKey] = "1";
        });
        for (var i = 0; i < 5; i++) on.Input.Submit($"cmd{i}");
        h.ServerSend(on, "Name: ");
        await Task.Delay(400);
        Ui.Drain();
        Assert.DoesNotContain("Pippin", h.Sent(on));
    }

    [AvaloniaFact]
    public void SessionsDialog_EditsPasswordAutoLoginAndPackages()
    {
        var credentials = new MemoryCredentialStore();
        var library = new ProfileLibrary(new CredentialProfileStore(new MemoryProfileStore(), credentials));
        var vm = new SessionsViewModel(library);
        var item = vm.SelectedProfile!;
        Assert.True(item.CanSavePassword);
        item.Password = "pw";
        item.SavePassword = true;
        item.AutoLogin = true;
        item.AddPackage("/tmp/extra.pkg");
        vm.SaveChanges();
        Assert.True(item.Profile.SavePassword);
        Assert.Equal("1", item.Profile.Options[AutoLogin.OptionKey]);
        Assert.Equal(Path.GetFullPath("/tmp/extra.pkg"), Assert.Single(PackageLoader.GetPaths(item.Profile)));
        Assert.Equal("pw", Assert.Single(credentials.Secrets).Value);
        item.RemovePackage(item.Packages[0].Path);
        Assert.Empty(PackageLoader.GetPaths(item.Profile));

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
