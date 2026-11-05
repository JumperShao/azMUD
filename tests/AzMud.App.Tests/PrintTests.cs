using AzMud.App.Output;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// File › Print (cMUD's Print: "the current screen, buffer, or selection. You can also toggle color or B&amp;W"): the
/// output's HTML export goes to the platform's print dialog (a fake here), in colour or black on white.
/// </summary>
public class PrintTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static NativeMenuItem MainMenuItem(Window window, params string[] path)
    {
        var menu = NativeMenu.GetMenu(window)!;
        NativeMenuItem? item = null;
        foreach (var header in path)
        {
            item = menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);
            menu = item.Menu!;
        }
        return item!;
    }

    private static async Task Receive(TransportHarness h, SessionViewModel tab, string text, string last)
    {
        h.ServerSend(tab, text);
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains(last), what: last);
    }

    [AvaloniaFact]
    public async Task Print_Scrollback_sends_the_output_in_its_colours_and_Colour_off_prints_black_on_white()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Printer");
        await Receive(h, tab, "\x1b[31mA red dragon\x1b[0m arrives.\r\nYou say <hello> & wave.\r\n", "You say <hello> & wave.");

        var print = MainMenuItem(window, "File", "Print");
        Assert.Equal(["Screen…", "Selection…", "Scrollback…", "Colour"],
            print.Menu!.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header));
        var colour = MainMenuItem(window, "File", "Print", "Colour");
        Assert.True(colour.IsChecked); // colour by default

        var scrollback = MainMenuItem(window, "File", "Print", "Scrollback…");
        await vm.PrintCommand.ExecuteAsync(scrollback.CommandParameter);
        var (html, title, background) = Assert.Single(h.Windows.Prints);
        Assert.Equal("Printer — scrollback", title);
        Assert.Contains("<title>Printer — scrollback</title>", html);
        Assert.Contains("A red dragon", html);
        Assert.Matches("color:#[0-9A-Fa-f]{6}[^>]*>A red dragon", html); // the red run keeps its colour
        Assert.Contains("You say &lt;hello&gt; &amp; wave.", html);
        Assert.Contains("font-size: 9pt", html);
        Assert.NotNull(background); // the pages get the output's background
        Assert.Equal("The print dialog is open.", tab.StatusText);

        // Colour off (cMUD's PrintColor): black text on white, no colours.
        vm.TogglePrintColourCommand.Execute(null);
        Assert.False(vm.PrintInColour);
        await vm.PrintCommand.ExecuteAsync("Scrollback");
        var (bw, _, noBackground) = h.Windows.Prints[^1];
        Assert.Null(noBackground);
        Assert.Contains("color:#000000", bw);
        Assert.Contains("background:#FFFFFF", bw);
        Assert.Contains("A red dragon arrives.", bw);
        Assert.DoesNotContain("<span", bw);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Print_Selection_prints_the_selected_text_and_asks_for_one_when_there_is_none()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Selector");
        await Receive(h, tab, "first line\r\nsecond line\r\n", "second line");

        await vm.PrintCommand.ExecuteAsync("Selection");
        Assert.Empty(h.Windows.Prints);
        Assert.Equal("Select some text in the output to print it.", tab.StatusText);

        var output = window.ActiveView!.Document!.Output;
        output.SelectAll();
        Ui.Drain();
        Assert.True(output.HasSelection);
        await vm.PrintCommand.ExecuteAsync("Selection");
        var (html, title, _) = Assert.Single(h.Windows.Prints);
        Assert.Equal("Selector — selection", title);
        Assert.Contains("first line", html);
        Assert.Contains("second line", html);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Print_Screen_prints_the_lines_the_output_shows()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Screen");
        await Receive(h, tab, string.Concat(Enumerable.Range(1, 300).Select(i => $"line number {i:000}\r\n")), "line number 300");
        using (window.CaptureRenderedFrame()) { } // lays the output out

        var shown = tab.LinesToPrint(PrintScope.Screen);
        Assert.NotEmpty(shown);
        Assert.True(shown.Count < 100, $"{shown.Count} lines: the screen, not the scrollback");
        Assert.Equal("line number 300", shown[^1].Text);
        await vm.PrintCommand.ExecuteAsync("Screen");
        var (html, title, _) = Assert.Single(h.Windows.Prints);
        Assert.Equal("Screen — screen", title);
        Assert.Contains("line number 300", html);
        Assert.DoesNotContain("line number 001", html);
        Assert.Equal(300, tab.LinesToPrint(PrintScope.Scrollback).Count(l => l.Text.StartsWith("line number", StringComparison.Ordinal)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task CMD_prints_as_cMUDs_Print_commands_do()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var tab = await h.ConnectAsync("Script");
        await Receive(h, tab, "something to print\r\n", "something to print");

        tab.Input.Submit("#CMD PrintScrollback");
        await Ui.WaitUntil(() => h.Windows.Prints.Count == 1, what: "PrintScrollback");
        Assert.Equal("Script — scrollback", h.Windows.Prints[0].Title);
        tab.Input.Submit("#CMD PrintColor");
        Ui.Drain();
        Assert.False(vm.PrintInColour);
        tab.Input.Submit("#CMD Print"); // no view: the last rows of the scrollback
        await Ui.WaitUntil(() => h.Windows.Prints.Count == 2, what: "Print");
        Assert.Equal("Script — screen", h.Windows.Prints[1].Title);
        Assert.Contains("something to print", h.Windows.Prints[1].Html);
        Assert.Null(h.Windows.Prints[1].Background);
    }

    [Fact]
    public void The_print_page_is_the_HTML_export_with_a_print_font()
    {
        var line = new StyledLine();
        line.Runs.Add(new TextRun("green ", new TextStyle(new RgbColor(0, 0xFF, 0), RgbColor.Default)));
        line.Runs.Add(new TextRun("<b>", TextStyle.Default));
        var colour = OutputPrinter.ToPrintHtml([line], "T & co", colour: true);
        Assert.StartsWith("<!DOCTYPE html>", colour);
        Assert.Contains("<title>T &amp; co</title>", colour);
        Assert.Contains(OutputFormatter.ToHtmlFragment([line], OutputPrinter.DefaultForeground, OutputPrinter.DefaultBackground), colour);
        Assert.Contains("print-color-adjust: exact", colour); // browsers print the background too
        var plain = OutputPrinter.ToPrintHtml([line], "T", colour: false);
        Assert.Contains(">green &lt;b&gt;</pre>", plain);
    }
}
