using AzMud.App.Views;

namespace AzMud.App.Tests;

/// <summary>
/// The image wheel-cycle list behind #SHOWPIC: newest 10 <c>_4</c> images in the current picture's directory,
/// oldest first, with the current joined picture used as the 10th entry when it is older than those 10.
/// </summary>
public class PictureCycleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "azmud-piccycle-" + Guid.NewGuid().ToString("N"));

    public PictureCycleTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* best effort: temp dir */ }
    }

    private string Write(string name, DateTime writeTime)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, []);
        File.SetLastWriteTimeUtc(path, writeTime);
        return path;
    }

    [Fact]
    public void Returns_newest_ten_joined_images_oldest_first_and_filters_the_rest()
    {
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var paths = new List<string>();
        for (var i = 0; i < 12; i++) paths.Add(Write($"img{i:D2}_4.png", baseTime.AddMinutes(i)));
        Write("img99_1.jpg", baseTime.AddDays(1)); // newest, but a single captcha tile -> filtered out
        Write("notes_4.txt", baseTime.AddDays(1)); // right suffix, not an image -> filtered out

        // Current file is among the newest 10 (img02..img11), so the plain newest-10 list is returned.
        var cycle = WindowService.BuildPictureCycle(paths[5]);

        Assert.Equal(10, cycle.Count);
        Assert.Equal(paths.Skip(2).Select(Path.GetFullPath), cycle); // oldest -> newest, img02..img11
        Assert.DoesNotContain(paths[0], cycle);
        Assert.DoesNotContain(paths[1], cycle);
        Assert.DoesNotContain(cycle, p => p.EndsWith("img99_1.jpg", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(cycle, p => p.EndsWith("notes_4.txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Current_file_outside_the_newest_ten_becomes_the_tenth_entry()
    {
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var oldest = Write("oldest_4.png", baseTime); // current, older than everything else
        var recent = new List<string>();
        for (var i = 0; i < 12; i++) recent.Add(Write($"new{i:D2}_4.png", baseTime.AddMinutes(i + 1)));

        var cycle = WindowService.BuildPictureCycle(oldest);

        Assert.Equal(10, cycle.Count);
        // The 9 newest neighbours, then the current picture as the 10th entry.
        Assert.Equal(recent.Skip(3).Select(Path.GetFullPath), cycle.Take(9));
        Assert.Equal(Path.GetFullPath(oldest), cycle[9]);
    }

    [Fact]
    public void Fewer_than_ten_joined_images_returns_all_of_them()
    {
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var a = Write("a_4.png", baseTime);
        var b = Write("b_4.jpg", baseTime.AddMinutes(1));
        var c = Write("c_4.GIF", baseTime.AddMinutes(2)); // case-insensitive extension
        Write("d_3.jpg", baseTime.AddMinutes(3)); // a single tile, never cycled

        var cycle = WindowService.BuildPictureCycle(a);

        Assert.Equal(new[] { a, b, c }.Select(Path.GetFullPath), cycle);
    }

    [Fact]
    public void A_current_file_without_the_suffix_is_not_added_to_the_cycle()
    {
        var baseTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var current = Write("shared.png", baseTime);
        var joined = Write("joined_4.jpg", baseTime.AddMinutes(1));

        var cycle = WindowService.BuildPictureCycle(current);

        Assert.Equal([Path.GetFullPath(joined)], cycle);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://example.com/a.png")]
    [InlineData("https://example.com/a.png")]
    public void No_local_source_yields_an_empty_list(string? source) =>
        Assert.Empty(WindowService.BuildPictureCycle(source));
}
