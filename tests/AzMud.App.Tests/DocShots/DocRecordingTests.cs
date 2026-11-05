using AzMud.App.Tests.Support;
using AzMud.App.Views;
using AzMud.Mapper.Walking;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;

namespace AzMud.App.Tests.DocShots;

/// <summary>
/// The documentation's recordings: frame sequences of the real windows (headless), written to
/// <c>pages/.build/frames/&lt;name&gt;/</c> and encoded to <c>pages/docs/media/&lt;name&gt;.mp4</c> (+ a poster) by
/// <c>pages/tools/encode.sh</c>. Opt-in with <c>AZMUD_DOCSHOTS=1</c> (pages/tools/shots.sh runs both).
/// </summary>
[Trait("Category", "DocShots")]
public sealed class DocRecordingTests
{
    private const int FrameMs = 100; // 10 frames a second

    /// <summary>Records <paramref name="window"/> while <paramref name="run"/> runs, then <paramref name="tailMs"/> more.</summary>
    private static async Task RecordAsync(TopLevel window, string name, Func<Task> run, int tailMs = 1200)
    {
        var dir = Path.Combine(DocShotTests.RepoRoot(), "pages", ".build", "frames", name);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        Directory.CreateDirectory(dir);
        var n = 0;
        var done = false;
        var frames = new List<WriteableBitmap>(); // kept in memory while recording: encoding a PNG per frame is slow
        void Frame()
        {
            Ui.Drain();
            frames.Add(window.CaptureRenderedFrame()!);
            n++;
        }
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var action = run().ContinueWith(_ => done = true, TaskScheduler.FromCurrentSynchronizationContext());
        var tail = 0;
        while (tail < tailMs)
        {
            Frame();
            await Task.Delay(FrameMs);
            if (done) tail += FrameMs;
            if (n > 900) break; // about a minute and a half at most
        }
        await action;
        for (var i = 0; i < frames.Count; i++)
        {
            frames[i].Save(Path.Combine(dir, $"{i:D4}.png"), PngBitmapEncoderOptions.Default);
            frames[i].Dispose();
        }
        // The real frame rate (a capture takes time of its own), so the video plays at the speed it happened.
        var fps = n / Math.Max(0.1, clock.Elapsed.TotalSeconds);
        File.WriteAllText(Path.Combine(dir, "fps.txt"), fps.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
    }

    private static void SkipUnlessAsked() =>
        Assert.SkipWhen(DocShotTests.OutDir is null, "set AZMUD_DOCSHOTS=1 to record the documentation's videos");

    [AvaloniaFact]
    public async Task Walk()
    {
        SkipUnlessAsked();
        await using var h = await DocShotTests.StartAsync();
        var window = new MapHostWindow { DataContext = h.MapperView, Width = 900, Height = 640 };
        window.Show();
        var view = h.MapperView.View;
        view.Scale = 0.42;
        view.CenterOnCurrentRoom();
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(350);
        h.MapperView.WalkMode = WalkMode.Slow;
        await RecordAsync(window, "walk", async () =>
        {
            await Task.Delay(600);
            h.MapperView.WalkTo(h.Key(2022)); // the lighthouse
            await Ui.WaitUntil(() => h.CurrentVnum == 2022 && !h.MapperView.IsWalking, 20000, what: "the walk");
        });
        window.Close();
    }

    private static async Task TypeAsync(MainWindow window, string text)
    {
        var box = window.ActiveView!.CommandInput;
        box.Text = "";
        foreach (var c in text)
        {
            box.Text += c;
            box.CaretIndex = box.Text!.Length;
            await Task.Delay(110);
        }
        await Task.Delay(300);
    }

    [AvaloniaFact]
    public async Task Alias()
    {
        SkipUnlessAsked();
        await using var h = await DocShotTests.StartAsync();
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 640 };
        window.Show();
        h.ViewModel.Input.Submit("look");
        await Task.Delay(300);
        await RecordAsync(window, "alias", async () =>
        {
            await Task.Delay(500);
            await TypeAsync(window, "kk goblin");
            h.ViewModel.Input.Submit("kk goblin");
            window.ActiveView!.CommandInput.Text = "";
            await Task.Delay(600);
        });
        window.Close();
    }

    [AvaloniaFact]
    public async Task Trigger()
    {
        SkipUnlessAsked();
        await using var h = await DocShotTests.StartAsync();
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 640 };
        window.Show();
        h.ViewModel.Input.Submit("look");
        await Task.Delay(300);
        await RecordAsync(window, "trigger", async () =>
        {
            await Task.Delay(800);
            h.Mud.Broadcast("\e[1;31mA goblin attacks you!\e[0m"); // the Fight back trigger answers: kk goblin
            await Task.Delay(1200);
            h.Mud.Broadcast("\e[1;35mMira tells you 'Need a hand?'\e[0m"); // into the Chat window
            await Task.Delay(800);
        });
        window.Close();
    }
}
