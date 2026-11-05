using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;

namespace AzMud.App.Tests;

/// <summary>Copy takes the selection made last: the scrollback's, though the command line keeps its command selected.</summary>
public class OutputCopyTests
{
    [AvaloniaFact]
    public async Task Copy_takes_a_scrollback_selection_made_after_the_command_lines()
    {
        await using var h = TransportHarness.Create();
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        var tab = await h.ConnectAsync("Copy");
        Ui.Drain();
        var view = window.ActiveView!;
        h.ServerSend(tab, "Hello from the scrollback\r\n");
        await Ui.WaitUntil(() => Enumerable.Range(0, tab.Output.Count).Any(i => tab.Output[tab.Output.FirstIndex + i].Text == "Hello from the scrollback"),
            what: "the line shown");

        // Enter keeps the command selected (cMUD), so the command line has a selection.
        view.CommandInput.Focus();
        view.CommandInput.Text = "say hi";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        Ui.Drain();
        Assert.Equal("say hi", view.CommandInput.SelectedText);

        // A selection in the scrollback, by dragging across the whole output.
        var output = view.Output;
        var from = output.TranslatePoint(new Point(2, 2), window)!.Value;
        var to = output.TranslatePoint(new Point(output.Bounds.Width - 20, output.Bounds.Height - 20), window)!.Value;
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        Ui.Drain();
        Assert.True(output.HasSelection);
        Assert.Equal("say hi", view.CommandInput.SelectedText); // the command line keeps its own

        await window.CopyAsync();
        await Ui.WaitUntil(() => window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult()?.Contains("Hello from the scrollback") == true,
            what: "the scrollback's text copied");

        // Selecting in the command line again makes it the latest.
        view.CommandInput.SelectionStart = 0;
        view.CommandInput.SelectionEnd = 3;
        await window.CopyAsync();
        await Ui.WaitUntil(() => window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == "say", what: "the command line's selection copied");
    }
}
