using AzMud.App.Sound;
using AzMud.App.Tests.Support;
using AzMud.Client.Mxp;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Sounds: the MSP/MXP rules with a fake player, the session wiring, and the real macOS player.</summary>
public class SoundTests
{
    private static (SoundManager Manager, FakeSoundPlayer Player, TempDir Dir) Create(FakeHttpHandler? http = null)
    {
        var dir = new TempDir();
        var player = new FakeSoundPlayer();
        var sounds = dir.File("sounds");
        Directory.CreateDirectory(Path.Combine(sounds, "combat"));
        foreach (var f in new[] { "hit.wav", "combat/sword.wav", "combat/swing1.wav", "combat/swing2.wav", "theme.mid", "rain.mp3" })
            File.WriteAllBytes(Path.Combine(sounds, f), [1, 2, 3]);
        var client = http is null ? null : new HttpClient(http);
        return (new SoundManager(player, sounds, client is null ? null : () => client), player, dir);
    }

    private static MediaRequest Sound(string file, int volume = 100, int repeats = 1, int priority = 50, string? type = null, string? url = null) =>
        new(MediaKind.Sound, file, volume, repeats, priority, true, type, url);

    private static MediaRequest Music(string file, int repeats = 1, bool @continue = true, string? url = null) =>
        new(MediaKind.Music, file, 100, repeats, 50, @continue, null, url);

    private static Task Settle() => Task.Delay(30);

    /// <summary>Waits (without a UI thread) until the condition holds.</summary>
    private static async Task WaitUntil(Func<bool> condition, string what)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > 5000) Assert.Fail($"Timed out waiting for {what}.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Sound_PlaysWithVolume_AndFindsFilesByTypeAndDefaultExtension()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        await m.HandleAsync(Sound("hit", volume: 40));
        var p = Assert.Single(player.Played);
        Assert.EndsWith("hit.wav", p.Path);
        Assert.Equal(40, p.Volume);
        p.Finish();
        await Settle();
        Assert.Null(m.CurrentSound);

        await m.HandleAsync(Sound("sword.wav", type: "combat"));
        Assert.EndsWith(Path.Combine("combat", "sword.wav"), player.Played[^1].Path);
        player.Played[^1].Finish();
        await Settle();

        await m.HandleAsync(Sound("swing*", type: "combat")); // a wildcard picks one of the matches
        Assert.Matches(@"swing[12]\.wav$", player.Played[^1].Path);
    }

    [Fact]
    public async Task Sound_Priority_HigherInterrupts_EqualOrLowerIsIgnored()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        await m.HandleAsync(Sound("hit", priority: 50));
        await m.HandleAsync(Sound("rain", priority: 50)); // equal: ignored while hit plays
        await m.HandleAsync(Sound("rain", priority: 10));
        Assert.Single(player.Played);
        await m.HandleAsync(Sound("rain", priority: 80)); // higher: interrupts
        Assert.Equal(2, player.Played.Count);
        Assert.True(player.Played[0].Stopped);
        Assert.EndsWith("rain.mp3", m.CurrentSound);
    }

    [Fact]
    public async Task Sound_Repeats_LoopsAndStopsOnOff()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        await m.HandleAsync(Sound("hit", repeats: 3));
        for (var i = 0; i < 3; i++)
        {
            await WaitUntil(() => player.Played.Count == i + 1, "play " + (i + 1));
            player.Played[i].Finish();
        }
        await Settle();
        Assert.Equal(3, player.Played.Count);
        Assert.Null(m.CurrentSound);

        await m.HandleAsync(Sound("hit", repeats: -1)); // L=-1 loops until stopped
        for (var i = 0; i < 4; i++)
        {
            await WaitUntil(() => player.Played.Count == 4 + i, "loop " + i);
            player.Played[^1].Finish();
        }
        await WaitUntil(() => player.Played.Count == 8, "still looping");
        await m.HandleAsync(Sound("Off"));
        Assert.True(player.Played[^1].Stopped);
        await Settle();
        Assert.Equal(8, player.Played.Count);
        Assert.Null(m.CurrentSound);
    }

    [Fact]
    public async Task Music_ContinuesTheSameFile_AndReplacesOtherMusic()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        await m.HandleAsync(Music("theme", repeats: -1));
        await m.HandleAsync(Music("theme")); // C=1: keeps playing
        Assert.Single(player.Played);
        await m.HandleAsync(Music("theme", @continue: false)); // C=0: restarts
        Assert.Equal(2, player.Played.Count);
        Assert.True(player.Played[0].Stopped);
        await m.HandleAsync(Music("rain"));
        Assert.True(player.Played[1].Stopped);
        Assert.EndsWith("rain.mp3", m.CurrentMusic);
        // Music and a sound play together.
        await m.HandleAsync(Sound("hit"));
        Assert.EndsWith("hit.wav", m.CurrentSound);
        Assert.EndsWith("rain.mp3", m.CurrentMusic);
        await m.HandleAsync(Music("off"));
        Assert.Null(m.CurrentMusic);
        Assert.NotNull(m.CurrentSound);
    }

    [Fact]
    public async Task MissingSound_IsDownloadedFromTheUrl_AndCached()
    {
        var http = new FakeHttpHandler();
        http.Responses["https://mud.example/sounds/weather/thunder.wav"] = [9, 9, 9];
        var (m, player, dir) = Create(http);
        using var _ = dir;
        await m.HandleAsync(Sound("Off", url: "https://mud.example/sounds/")); // the default URL
        Assert.Equal("https://mud.example/sounds/", m.DefaultUrl);
        await m.HandleAsync(Sound("thunder", type: "weather"));
        var cached = Path.Combine(m.SoundsDirectory, "weather", "thunder.wav");
        Assert.True(File.Exists(cached));
        Assert.Equal(cached, player.Played.Single().Path);
        player.Played[0].Finish();
        await Settle();
        await m.HandleAsync(Sound("thunder", type: "weather"));
        Assert.Single(http.Requests); // the second time from the cache
        Assert.Equal(2, player.Played.Count);

        // Unknown files are reported; paths outside the sounds folder are refused.
        var problems = new List<string>();
        m.Problem += problems.Add;
        await m.HandleAsync(Sound("nothere", priority: 90));
        await m.HandleAsync(Sound("../../etc/passwd", priority: 95));
        Assert.Contains("Sound not found: nothere", problems);
        Assert.Contains(problems, p => p.StartsWith("Sound download failed (404)", StringComparison.Ordinal));
        Assert.Contains("Sound not found: ../../etc/passwd", problems);
        Assert.Equal(2, http.Requests.Count); // nothere.wav was tried, the escape was not
    }

    [Fact]
    public async Task Play_Beep_AndMedia()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        m.PlayFile("hit.wav");
        m.PlayFile("rain.mp3"); // #PLAY files play together
        Assert.Equal(2, m.ScriptedCount);
        m.Command("pause");
        Assert.All(player.Played, p => Assert.True(p.Paused));
        m.Command("resume");
        Assert.All(player.Played, p => Assert.False(p.Paused));
        m.PlayFile("off");
        Assert.All(player.Played, p => Assert.True(p.Stopped));
        await Settle();
        Assert.Equal(0, m.ScriptedCount);
        m.PlayFile(null);
        Assert.Equal(1, player.Beeps);
        await m.HandleAsync(Sound("hit"));
        m.Command("stop");
        Assert.Null(m.CurrentSound);
        m.Muted = true;
        m.PlayFile("hit.wav");
        m.PlayFile(null);
        await m.HandleAsync(Sound("hit"));
        Assert.Equal(3, player.Played.Count);
        Assert.Equal(1, player.Beeps);
    }

    [Fact]
    public async Task Beep_WithANumber_AndMediaRewind()
    {
        var (m, player, dir) = Create();
        using var _ = dir;
        // #BEEP 16: "the corresponding windows event is played"; 0 is the current beep sound.
        m.Beep(16);
        m.Beep(0);
        Assert.Equal([16], player.EventBeeps);
        Assert.Equal(1, player.Beeps);

        // #MEDIA rewind: "send media back to beginning": the file starts again.
        m.PlayFile("rain.mp3");
        m.Command("rewind");
        await WaitUntil(() => player.Played.Count == 2, "the file to start again");
        Assert.True(player.Played[0].Stopped);
        Assert.EndsWith("rain.mp3", player.Played[1].Path);
        Assert.Equal(1, m.ScriptedCount);
        player.Played[1].Finish();
        await WaitUntil(() => m.ScriptedCount == 0, "the file to end");
        Assert.Equal(2, player.Played.Count);
    }

    [AvaloniaFact]
    public async Task Session_PlaysMspPlayAndBeep()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Noisy");
        var sounds = Path.Combine(s.ProfileDirectory, "sounds");
        Directory.CreateDirectory(sounds);
        await File.WriteAllBytesAsync(Path.Combine(sounds, "bell.wav"), [1]);
        h.ServerSend(s, "!!SOUND(bell V=30 P=60)\r\nThe bell rings.\r\n");
        await Ui.WaitUntil(() => h.Sound.Played.Count == 1, what: "the MSP sound");
        Assert.Equal(30, h.Sound.Played[0].Volume);
        await Ui.WaitUntil(() => TransportHarness.Lines(s).Contains("The bell rings."), what: "the text");
        Assert.DoesNotContain(TransportHarness.Lines(s), l => l.Contains("!!SOUND"));

        s.Input.Submit("#PLAY bell.wav");
        await Ui.WaitUntil(() => h.Sound.Played.Count == 2, what: "#PLAY");
        s.Input.Submit("#BEEP");
        Assert.Equal(1, h.Sound.Beeps);

        // View › Sounds off mutes the session (and is remembered in the profile).
        h.ViewModel.ToggleSoundsCommand.Execute(null);
        Assert.False(s.SoundsOn);
        s.Input.Submit("#BEEP");
        Assert.Equal(1, h.Sound.Beeps);
        Assert.Equal("0", s.Session!.Profile.Options[AzMud.App.ViewModels.SessionViewModel.SoundOptionKey]);
    }

    [Fact]
    public async Task MacPlayer_PlaysASystemSound_AndStops()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && File.Exists("/System/Library/Sounds/Ping.aiff"), "macOS only");
        var player = new MacSoundPlayer();
        Assert.True(player.IsAvailable);
        var playback = player.Play("/System/Library/Sounds/Ping.aiff", 20);
        Assert.NotNull(playback);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        playback!.Stop();
        await playback.Completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        playback.Dispose();
        Assert.Null(player.Play("/nonexistent/file.wav", 50));
    }
}
