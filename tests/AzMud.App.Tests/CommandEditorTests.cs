using AzMud.App.Controls;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's command editor: "Shift-Ctrl-Enter open text editor window" on the command line, and in the editor
/// "Ctrl-Shift-Enter send and close" (help, "Keyboard shortcuts"). On macOS ⌘⇧↩ does the same.
/// </summary>
public class CommandEditorTests
{
    private static (Window Window, CommandTextBox Box, CommandInputViewModel Input, List<string> Opened) CommandLine()
    {
        var opened = new List<string>();
        var input = new CommandInputViewModel(_ => { }) { ShowEditor = opened.Add };
        var box = new CommandTextBox { Controller = input };
        var window = new Window { Content = box, Width = 600, Height = 200 };
        window.Show();
        box.Focus();
        Ui.Drain();
        return (window, box, input, opened);
    }

    [AvaloniaFact]
    public void Ctrl_Shift_Enter_and_Cmd_Shift_Enter_open_the_editor_on_the_command_line()
    {
        var (window, box, _, opened) = CommandLine();
        window.KeyTextInput("say hello");
        Ui.Drain();
        window.KeyPress(Key.Enter, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Enter, null);
        Ui.Drain();
        Assert.Equal(["say hello"], opened);
        Assert.Equal("say hello", box.Text); // no new line, nothing sent

        window.KeyPress(Key.Enter, RawInputModifiers.Meta | RawInputModifiers.Shift, PhysicalKey.Enter, null);
        Ui.Drain();
        Assert.Equal(["say hello", "say hello"], opened);

        // Shift+Enter alone still makes a new line.
        window.KeyPress(Key.Enter, RawInputModifiers.Shift, PhysicalKey.Enter, null);
        Ui.Drain();
        Assert.Equal(2, opened.Count);
        Assert.Contains("\n", box.Text ?? "");
        window.Close();
    }

    [AvaloniaFact]
    public void Ctrl_Backspace_clears_the_command_line()
    {
        var (window, box, _, _) = CommandLine();
        window.KeyTextInput("tell zugg a long message");
        Ui.Drain();
        window.KeyPress(Key.Back, RawInputModifiers.Control, PhysicalKey.Backspace, null);
        Ui.Drain();
        Assert.Equal("", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Send_sends_each_line_and_Cancel_keeps_the_command_line()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Editor");
        tab.Input.SetText("say one");
        Ui.Drain();

        // Cancel: nothing is sent and the command line keeps its text.
        h.Windows.EditCommandEditor = e =>
        {
            Assert.Equal("say one", e.Text);
            e.Text = "changed";
            e.Cancel();
        };
        Assert.True(tab.Input.OpenEditor(tab.Input.Text));
        Ui.Drain();
        Assert.Single(h.Windows.CommandEditors);
        Assert.False(h.Windows.CommandEditors[0].Sent);
        Assert.Equal("say one", tab.Input.Text);
        Assert.DoesNotContain("changed", h.Sent(tab));

        // Send: a line per command (the trailing new line sends nothing), through the history.
        h.Windows.EditCommandEditor = e =>
        {
            e.Text = "say one\r\nsay two\n";
            e.Send();
        };
        await tab.OpenCommandEditorAsync();
        await h.WaitSent(tab, "say two\r\n");
        Assert.Contains("say one\r\nsay two\r\n", h.Sent(tab));
        Assert.DoesNotContain("say two\r\n\r\n", h.Sent(tab));
        Assert.True(h.Windows.CommandEditors[1].Sent);
        Assert.Equal("say one\nsay two", tab.Input.History.Items[^1]);
    }

    [AvaloniaFact]
    public void The_editor_window_sends_with_Ctrl_Shift_Enter_and_Enter_makes_a_new_line()
    {
        using var errors = new BindingErrors();
        string? sent = null;
        var vm = new CommandEditorViewModel("north", text => sent = text);
        var window = new CommandEditorWindow { DataContext = vm };
        window.Show();
        Ui.Drain();
        Assert.True(window.Editor.IsFocused);
        Assert.Equal(5, window.Editor.CaretIndex);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyTextInput("east");
        Ui.Drain();
        Assert.Null(sent);
        Assert.Equal("north\neast", vm.Text.Replace("\r\n", "\n"));
        UiShots.Save(window, "command-editor.png");

        window.KeyPress(Key.Enter, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.Enter, null);
        Ui.Drain();
        Assert.Equal("north\neast", sent);
        Assert.True(vm.Sent);
        Assert.False(window.IsVisible);
        Assert.Empty(errors.Errors);
    }
}
