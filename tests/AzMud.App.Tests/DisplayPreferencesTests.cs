using AzMud.App.Controls;
using AzMud.App.Output;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Ansi;
using AzMud.Core.Model;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The small preferences of §19: the command-line and status fonts, line spacing and wrap indent, colour syntax on
/// paste, LogAfterTrig, the anti-spam and the special-character switches, and the log viewer.
/// </summary>
public class DisplayPreferencesTests
{
    private static MudTextView View(int wrapIndent, double spacing, out Window window, params string[] lines)
    {
        var buffer = new OutputBuffer(100);
        foreach (var l in lines) buffer.Append(new StyledLine(l));
        var view = new MudTextView
        {
            Buffer = buffer, FontFamily = new FontFamily("Courier New"), FontSize = 12, WrapIndent = wrapIndent, LineSpacing = spacing, WrapColumn = 20,
        };
        window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();
        window.UpdateLayout();
        return view;
    }

    [AvaloniaFact]
    public void Line_spacing_adds_to_every_row()
    {
        var plain = View(0, 0, out var w1, "one").RowHeight;
        var spaced = View(0, 6, out var w2, "one").RowHeight;
        Assert.Equal(plain + 6, spaced, 3);
        w1.Close();
        w2.Close();
    }

    [AvaloniaFact]
    public void Wrapped_rows_start_the_wrap_indent_further_in()
    {
        const string text = "aaaa bbbb cccc dddd eeee ffff gggg hhhh";
        var view = View(3, 0, out var window, text);
        var line = view.Buffer![view.Buffer.FirstIndex];
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "wrap-indent.png");
        var second = text.IndexOf("eeee", StringComparison.Ordinal); // wrap column 20: "eeee" starts the second row
        Assert.Equal(3, view.RowsOfLine(line)); // the wrapped part is 3 columns narrower: 20, then 17 and 17
        Assert.Equal(0, view.CharacterBounds(line, 0).Left, 1);
        Assert.Equal(3 * view.CharWidth, view.CharacterBounds(line, second).Left, 1);
        Assert.True(view.CharacterBounds(line, second).Top > 0);
        view.WrapIndent = 0;
        Assert.Equal(0, view.CharacterBounds(line, second).Left, 1);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_session_applies_the_fonts_spacing_indent_and_client_options()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var tab = vm.Active;
        Assert.Equal(tab.OutputFont, tab.InputFont); // empty: the output font
        vm.Prefs.Set("InputFontName", null, "Courier New");
        vm.Prefs.Set("InputFontSize", null, "17");
        Assert.Equal("Courier New", tab.InputFont.Name);
        Assert.Equal(17, tab.InputFontSize);
        vm.Prefs.Set("StatusFontName", null, "Menlo");
        vm.Prefs.Set("StatusFontSize", null, "10");
        Assert.Equal("Menlo", tab.StatusStrip.Window.Font!.Name);
        Assert.Equal(10, tab.StatusStrip.Window.FontSize);
        Assert.Equal(3, tab.WrapIndent); // cMUD's default
        vm.Prefs.Set("WrapIndent", null, "5");
        vm.Prefs.Set("VerticalAdjust", null, "2");
        Assert.Equal((5, 2.0), (tab.WrapIndent, tab.LineSpacing));
    }

    [AvaloniaFact]
    public void The_editor_font_is_every_script_editors()
    {
        using var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        try
        {
            var editor = new ScriptEditor { Text = "#SAY hello" };
            var window = new Window { Content = editor, Width = 500, Height = 300 };
            window.Show();
            Ui.Drain();
            Assert.Equal(ScriptEditorFont.DefaultSize, editor.FontSize); // 0: the editors' own size
            Assert.Equal(new FontFamily(AzMud.App.Services.PlatformInfo.DefaultMonospaceFont), editor.FontFamily); // empty: the monospace font

            vm.Prefs.Set("EditorFontName", null, "Courier New");
            vm.Prefs.Set("EditorFontSize", null, "18");
            Ui.Drain();
            Assert.Equal("Courier New", editor.FontFamily.Name);
            Assert.Equal(18, editor.FontSize);
            var inner = editor.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().Single();
            Assert.Equal(18, inner.FontSize); // the text area takes it
            Assert.Equal(("Courier New", 18d), ScriptEditorFont.Current);

            // The Styles › General page lists them after the status window's.
            var prefs = vm.CreatePreferencesViewModel();
            Assert.True(prefs.ShowPage("Styles/General"));
            Assert.Equal(["EditorFontName", "EditorFontSize"], prefs.VisibleItems.Select(i => i.Definition.Id).TakeLast(2));
            window.Close();
        }
        finally
        {
            vm.Prefs.Set("EditorFontName", null, "");
            vm.Prefs.Set("EditorFontSize", null, "0");
        }
    }

    [AvaloniaFact]
    public async Task LogAfterTrig_and_the_anti_spam_reach_the_client_session()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Spam");
        var o = tab.Client!.Client.Options;
        Assert.True(o.LogAfterTriggers);
        Assert.Equal(0, o.SpamLimit);
        var profile = tab.Session!.Profile;
        h.ViewModel.Prefs.Set("LogAfterTrig", profile, "0");
        h.ViewModel.Prefs.Set("SpamLimit", null, "2");
        h.ViewModel.Prefs.Set("SpamCommand", null, "look");
        Assert.False(o.LogAfterTriggers);
        Assert.Equal((2, "look"), (o.SpamLimit, o.SpamCommand));
        for (var i = 0; i < 3; i++) tab.Input.Submit("kill rat");
        await h.WaitSent(tab, "kill rat\r\nkill rat\r\nlook\r\nkill rat\r\n");
    }

    [AvaloniaFact]
    public async Task Colour_syntax_pastes_copied_output_with_the_muds_colour_codes()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Aard");
        var profile = tab.Session!.Profile;
        var red = new StyledLine();
        red.Append("Hi ", new TextStyle(AnsiPalette.ZMud[1], RgbColor.Default));
        red.Append("there", new TextStyle(AnsiPalette.ZMud[4], RgbColor.Default));
        OutputClipboard.Remember("Hi there", [red]);
        Assert.Null(tab.ColorSyntaxPaste("Hi there")); // colour syntax is off
        h.ViewModel.Prefs.Set("ColorSyntax", profile, "1");
        Assert.True(profile.ColorCodes.Enabled);
        Assert.Equal("Hi @bthere", tab.ColorSyntaxPaste("Hi there")); // Aardwolf's codes: no code for the colour it starts in (red), then blue
        Assert.Null(tab.ColorSyntaxPaste("something else")); // not the copied text: pasted as it is
        h.ViewModel.Prefs.Set("colsyxFore", profile, "{F");
        h.ViewModel.Prefs.Set("colstxFore4", profile, "R");
        Assert.Equal("Hi {bthere", tab.ColorSyntaxPaste("Hi there"));
        OutputClipboard.Clear();
    }

    [AvaloniaFact]
    public async Task Colour_syntax_pastes_256_colours_as_xterm_codes()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Aard");
        var profile = tab.Session!.Profile;
        h.ViewModel.Prefs.Set("ColorSyntax", profile, "1");
        var line = new StyledLine();
        line.Append("R", new TextStyle(AnsiPalette.ZMud.Get256(202), RgbColor.Default));
        line.Append("a", new TextStyle(AnsiPalette.ZMud.Get256(208), RgbColor.Default));
        line.Append("g", new TextStyle(AnsiPalette.ZMud.Get256(240), RgbColor.Default));
        line.Append("!", new TextStyle(AnsiPalette.ZMud[1], RgbColor.Default));
        OutputClipboard.Remember("Rag!", [line]);
        Assert.Equal("R@x208a@x240g@r!", tab.ColorSyntaxPaste("Rag!")); // Aardwolf's @x000-@x255 (none for the first colour), then a DOS colour
        h.ViewModel.Prefs.Set("colsyx256", profile, "{xN}");
        Assert.Equal("R{x208}a{x240}g@r!", tab.ColorSyntaxPaste("Rag!"));
        OutputClipboard.Clear();
    }

    [AvaloniaFact]
    public async Task Colour_syntax_leaves_out_the_colour_the_copied_text_starts_in()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Aard");
        var profile = tab.Session!.Profile;
        h.ViewModel.Prefs.Set("ColorSyntax", profile, "1");
        // Text in one colour pastes without colour codes.
        var green = new StyledLine();
        green.Append("You say 'hello'", new TextStyle(AnsiPalette.ZMud[2], RgbColor.Default));
        OutputClipboard.Remember("You say 'hello'", [green]);
        Assert.Equal("You say 'hello'", tab.ColorSyntaxPaste("You say 'hello'"));
        // Over several lines: a code where the colour changes, also from one line to the next, not on each line.
        var first = new StyledLine();
        first.Append("one", new TextStyle(AnsiPalette.ZMud[2], RgbColor.Default));
        var second = new StyledLine();
        second.Append("two ", new TextStyle(AnsiPalette.ZMud[2], RgbColor.Default));
        second.Append("three", new TextStyle(AnsiPalette.ZMud[1], RgbColor.Default));
        var third = new StyledLine();
        third.Append("four", new TextStyle(AnsiPalette.ZMud[1], RgbColor.Default));
        OutputClipboard.Remember("one\ntwo three\nfour", [first, second, third]);
        Assert.Equal("one\ntwo @rthree\nfour", tab.ColorSyntaxPaste("one\ntwo three\nfour"));
        OutputClipboard.Clear();
    }

    [AvaloniaFact]
    public async Task Shift_with_the_paste_pastes_without_colour_codes()
    {
        var box = new CommandTextBox { PasteTransform = t => "@r" + t };
        var window = new Window { Content = box };
        window.Show();
        await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(window.Clipboard!, "Hi there");
        box.Text = "say ";
        box.CaretIndex = 4;
        var modifier = AzMud.App.Services.PlatformInfo.IsMacOS ? Avalonia.Input.KeyModifiers.Meta : Avalonia.Input.KeyModifiers.Control;
        box.RaiseEvent(new Avalonia.Input.KeyEventArgs
        {
            RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = Avalonia.Input.Key.V,
            KeyModifiers = modifier | Avalonia.Input.KeyModifiers.Shift,
        });
        for (var i = 0; i < 50 && box.Text == "say "; i++)
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        }
        Assert.Equal("say Hi there", box.Text); // the transform (colour codes) is not used
        window.Close();
    }

    [AvaloniaFact]
    public void The_command_line_pastes_the_transformed_text()
    {
        var box = new CommandTextBox { PasteTransform = t => "[" + t + "]" };
        var window = new Window { Content = box };
        window.Show();
        box.Text = "say ";
        box.CaretIndex = 4;
        box.InsertText("x");
        Assert.Equal("say x", box.Text);
        Assert.Equal(5, box.CaretIndex);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_special_character_switches_take_effect_on_the_command_line()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Chars");
        var profile = tab.Session!.Profile;
        h.ViewModel.Prefs.Set("SepCharEn", profile, "0");
        Assert.Equal("0", profile.Options["pref.SepCharEn"]);
        tab.Input.Submit("say a;b");
        await h.WaitSent(tab, "say a;b\r\n");
        h.ViewModel.Prefs.Set("SepCharEn", profile, "1");
        Assert.False(profile.Options.ContainsKey("pref.SepCharEn"));
        tab.Input.Submit("say c;say d");
        await h.WaitSent(tab, "say c\r\nsay d\r\n");
    }

    [AvaloniaFact]
    public async Task View_log_opens_a_coloured_log()
    {
        await using var h = TransportHarness.Create();
        var path = h.Dir.File("session.log");
        File.WriteAllText(path, "\u001b[31mred line\u001b[0m\nplain line\n");
        var log = await h.ViewModel.ViewLogAsync(path);
        Assert.NotNull(log);
        Assert.Equal(2, log!.Output.Count);
        Assert.Equal("red line", log.Output[log.Output.FirstIndex].Text);
        Assert.False(log.Output[log.Output.FirstIndex].StyleAt(0).Foreground.IsDefault);
        Assert.Contains("2 lines", log.Summary);
        Assert.Null(await h.ViewModel.ViewLogAsync(h.Dir.File("missing.log")));

        using var errors = new BindingErrors();
        var window = new AzMud.App.Views.LogViewerWindow { DataContext = log };
        window.Show();
        Ui.Drain();
        log.Find.Open();
        log.Find.Query = "plain";
        Ui.Drain();
        Assert.NotNull(log.Find.Current);
        window.Close();
        Assert.Empty(errors.Errors);
    }
}
