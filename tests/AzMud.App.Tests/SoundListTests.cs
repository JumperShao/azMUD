using AzMud.App.Sound;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Client.Mxp;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>cMUD's MSP Sounds list: the sounds received, per-sound and per-class switches, the user's file and URL.</summary>
public class SoundListTests
{
    private static (SoundManager Manager, FakeSoundPlayer Player, SoundList List, Profile Profile, TempDir Dir) Create()
    {
        var dir = new TempDir();
        var sounds = dir.File("sounds");
        Directory.CreateDirectory(Path.Combine(sounds, "combat"));
        foreach (var f in new[] { "hit.wav", "combat/sword.wav", "rain.mp3", "mine.wav" }) File.WriteAllBytes(Path.Combine(sounds, f), [1, 2, 3]);
        var player = new FakeSoundPlayer();
        var profile = new Profile { Name = "Sounds" };
        var list = new SoundList(profile);
        return (new SoundManager(player, sounds) { List = list }, player, list, profile, dir);
    }

    private static MediaRequest Sound(string file, string? type = null, string? url = null) => new(MediaKind.Sound, file, 60, 1, 50, true, type, url);

    private static void FinishAll(FakeSoundPlayer player)
    {
        foreach (var p in player.Played) p.Finish();
    }

    [Fact]
    public async Task Every_sound_received_is_listed_with_its_class_trigger_and_url_and_kept_in_the_profile()
    {
        var (m, player, list, profile, dir) = Create();
        using var _ = dir;
        await m.HandleAsync(Sound("sword.wav", type: "combat", url: "http://sounds.example/"));
        FinishAll(player);
        await Task.Delay(20, TestContext.Current.CancellationToken);
        await m.HandleAsync(Sound("missing.wav"));
        var entries = list.Entries;
        Assert.Equal(["sword.wav", "missing.wav"], entries.Select(e => e.Name));
        var sword = entries[0];
        Assert.Equal(("combat", "http://sounds.example/", "!!SOUND(sword.wav V=60 T=combat U=http://sounds.example/)"), (sword.Class, sword.Url, sword.Trigger));
        Assert.False(sword.Missing);
        Assert.True(entries[1].Missing); // cMUD shows these in red
        // A new session of the same profile has the list.
        var again = new SoundList(profile);
        Assert.Equal(["sword.wav", "missing.wav"], again.Entries.Select(e => e.Name));
        Assert.Equal("combat", again.Entries[0].Class);
    }

    [Fact]
    public async Task A_sound_or_a_class_switched_off_is_not_played_and_a_file_of_the_users_replaces_the_muds()
    {
        var (m, player, list, _, dir) = Create();
        using var _d = dir;
        await m.HandleAsync(Sound("hit.wav"));
        await m.HandleAsync(Sound("sword.wav", type: "combat"));
        FinishAll(player);
        await Task.Delay(20, TestContext.Current.CancellationToken);
        player.Played.Clear();

        var entries = list.Entries.ToList();
        entries.Single(e => e.Name == "hit.wav").Enabled = false;
        list.Apply(entries, ["combat"]);
        await m.HandleAsync(Sound("hit.wav"));
        await m.HandleAsync(Sound("sword.wav", type: "combat"));
        Assert.Empty(player.Played);

        entries = list.Entries.ToList();
        var hit = entries.Single(e => e.Name == "hit.wav");
        hit.Enabled = true;
        hit.File = "mine.wav";
        list.Apply(entries, []);
        await m.HandleAsync(Sound("hit.wav"));
        Assert.EndsWith("mine.wav", Assert.Single(player.Played).Path);
        FinishAll(player);
        await Task.Delay(20, TestContext.Current.CancellationToken);
        await m.HandleAsync(Sound("sword.wav", type: "combat")); // the class is on again
        Assert.EndsWith("sword.wav", player.Played[^1].Path);
    }

    [AvaloniaFact]
    public async Task The_window_edits_a_draft_that_Save_applies_and_Cancel_throws_away()
    {
        var (m, player, list, _, dir) = Create();
        using var _d = dir;
        await m.HandleAsync(Sound("hit.wav"));
        await m.HandleAsync(Sound("sword.wav", type: "combat"));
        FinishAll(player);
        var played = new List<string>();
        var vm = new SoundListViewModel(list, played.Add);
        Assert.Equal(["-All-", "combat"], vm.Classes);
        vm.SelectedClass = "combat";
        Assert.Equal(["sword.wav"], vm.Rows.Select(r => r.Name));
        Assert.Same(vm.Rows[0], vm.Selected);
        vm.ClassEnabled = false;
        vm.Selected!.Url = "http://other.example/";
        vm.PlayCommand.Execute(null);
        Assert.EndsWith("sword.wav", Assert.Single(played));
        Assert.True(vm.HasChanges);

        var cancelled = new SoundListViewModel(list);
        cancelled.Rows[0].Enabled = false;
        cancelled.CancelCommand.Execute(null);
        Assert.All(list.Entries, e => Assert.True(e.Enabled));

        var closed = false;
        vm.CloseRequested += () => closed = true;
        vm.SaveCommand.Execute(null);
        Assert.True(closed);
        Assert.Equal(["combat"], list.ClassesOff);
        Assert.Equal("http://other.example/", list.Entries.Single(e => e.Name == "sword.wav").Url);

        using var errors = new BindingErrors();
        var window = new SoundListWindow { DataContext = new SoundListViewModel(list) };
        window.Show();
        Ui.Drain();
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task A_session_keeps_its_sound_list_and_Settings_MSP_Sounds_shows_it()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Msp");
        Assert.NotNull(tab.CreateSoundListViewModel());
        Assert.NotNull(await Task.FromResult(tab.CreateSoundListViewModel()!.Rows));
        await h.ViewModel.ShowSoundListCommand.ExecuteAsync(null); // the fake window service shows nothing
    }
}
