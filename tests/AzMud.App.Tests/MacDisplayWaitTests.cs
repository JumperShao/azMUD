using AzMud.App.Services;

namespace AzMud.App.Tests;

/// <summary>
/// macOS: Avalonia's render timer cannot start while no display is awake, so azMUD waits for a display at start-up instead
/// of crashing ("not able to start the RenderTimer", -6661).
/// </summary>
public class MacDisplayWaitTests
{
    [Theory]
    [InlineData(new[] { false }, true)]
    [InlineData(new[] { true }, false)] // the only display asleep (lid closed, display sleep)
    [InlineData(new[] { true, false }, true)] // an external display awake is enough
    [InlineData(new bool[0], false)] // no display online yet
    public void A_display_link_can_start_only_with_an_awake_display(bool[] asleep, bool expected) =>
        Assert.Equal(expected, MacDisplayWait.CanRender(asleep));

    [Fact]
    public void Only_Avalonias_render_timer_failure_counts_as_no_display()
    {
        Assert.True(MacDisplayWait.IsNoDisplayFailure(
            new InvalidOperationException("Avalonia.Native was not able to start the RenderTimer. Native error code is: -6661")));
        Assert.False(MacDisplayWait.IsNoDisplayFailure(new InvalidOperationException("Something else")));
        Assert.False(MacDisplayWait.IsNoDisplayFailure(new IOException("RenderTimer")));
    }

    [Fact]
    public void The_retry_happens_once()
    {
        // The new process carries the marker, so a second failed start crashes instead of relaunching for ever.
        Environment.SetEnvironmentVariable(MacDisplayWait.RelaunchedVariable, "1");
        try
        {
            Assert.False(MacDisplayWait.RelaunchWhenDisplayWakes([]));
        }
        finally
        {
            Environment.SetEnvironmentVariable(MacDisplayWait.RelaunchedVariable, null);
        }
    }

    [Fact]
    public async Task Waiting_returns_at_once_while_a_display_is_awake()
    {
        // On a test machine with a screen (or on Linux and Windows, where there is nothing to wait for).
        if (OperatingSystem.IsMacOS() && !MacDisplayWait.CanRender(MacDisplayWait.DisplaysAsleepForTests())) return;
        var token = TestContext.Current.CancellationToken;
        await Task.Run(MacDisplayWait.WaitForDisplay, token).WaitAsync(TimeSpan.FromSeconds(5), token);
    }
}
