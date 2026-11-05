using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>Keys typed in a floating dock window (a floating capture window) reach the macros and the command line.</summary>
public class FloatingKeysTests
{
    private static async Task<(TransportHarness H, MainWindow Window, ViewModels.SessionViewModel Tab, ToolHostWindow Host)> FloatingAsync()
    {
        var h = TransportHarness.Create();
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        var tab = await h.ConnectAsync("Floaty");
        tab.Input.Submit("#WIN tells {Bob tells you: psst}");
        Ui.Drain();
        var tool = tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        tab.Layout.Float(tool);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tool)!.Host);
        host.Activate();
        Ui.Drain();
        return (h, window, tab, host);
    }

    [AvaloniaFact]
    public async Task Typing_in_a_floating_window_goes_to_the_command_line()
    {
        var (h, window, tab, host) = await FloatingAsync();
        await using var _ = h;
        foreach (var c in "look")
        {
            host.KeyPress(Key.A + (c - 'a'), RawInputModifiers.None, PhysicalKey.A + (c - 'a'), c.ToString());
            host.KeyTextInput(c.ToString());
            Ui.Drain();
        }
        Assert.Equal("look", window.ActiveView!.CommandInput.Text);
        Assert.True(window.ActiveView.CommandInput.IsFocused);
        host.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Drain();
        await h.WaitSent(tab, "look\r\n");
        // The command stays, selected (cMUD's default): typing replaces it.
        Assert.Equal("look", window.ActiveView.CommandInput.Text);
        Assert.Equal("look", window.ActiveView.CommandInput.SelectedText);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Macros_run_from_a_floating_window()
    {
        var (h, window, tab, host) = await FloatingAsync();
        await using var _ = h;
        tab.Input.Submit("#KEY F5 {say from the macro}");
        Ui.Drain();
        host.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
        Ui.Drain();
        await h.WaitSent(tab, "say from the macro\r\n");

        // Backspace edits the command line too.
        tab.Input.SetText("north");
        Ui.Drain();
        window.ActiveView!.CommandInput.CaretIndex = 5;
        host.Activate();
        host.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Ui.Drain();
        Assert.Equal("nort", window.ActiveView.CommandInput.Text);
        window.Close();
    }
}
