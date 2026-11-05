using AzMud.App.Controls;
using AzMud.App.Scripting;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor's help while typing (cMUD's code completion, code hints, folding, brace matching, F1 and the
/// syntax editor colours): the logic of <see cref="ScriptAssistance"/> and <see cref="ScriptText"/>, and the
/// <see cref="ScriptEditor"/> in a window.
/// </summary>
public class EditorAssistanceTests
{
    private static Profile ProfileWithVariables()
    {
        var profile = new Profile { Name = "Assist" };
        profile.Root.Add(new Variable { Name = "hp", Value = "100" });
        profile.Root.Add(new Variable { Name = "hpmax", Value = "250" });
        profile.Root.Add(new ClassFolder { Name = "combat" }).Add(new Variable { Name = "target", Value = "orc" });
        return profile;
    }

    private static ScriptAssistance Assistance(Profile? profile = null, Action<string?>? help = null) =>
        new(() => profile ?? ProfileWithVariables(), showHelp: help);

    // ------------------------------------------------------------------ completion

    [Fact]
    public void Commands_complete_in_the_case_typed_with_their_syntax()
    {
        var completion = Assistance().Complete("#al", 3, ScriptLanguage.ZScript)!;
        Assert.Equal((0, 3, "#al"), (completion.Start, completion.Length, completion.Prefix));
        var alias = Assert.Single(completion.Items, i => i.Text == "#alias");
        Assert.Equal(CompletionKind.Command, alias.Kind);
        Assert.Equal("#ALIAS  (#AL)", alias.Label);
        Assert.Equal("#AL [aliasname {commands} classname]", alias.Signature);
        Assert.Equal("Assign a command to a short-cut name.", alias.Description);
        Assert.Contains(completion.Items, i => i.Text == "#all");
        Assert.All(completion.Items, i => Assert.StartsWith("#al", i.Text, StringComparison.Ordinal));
        Assert.Contains(Assistance().Complete("#TR", 3, ScriptLanguage.ZScript)!.Items, i => i.Text == "#TRIGGER");
    }

    [Fact]
    public void Functions_and_predefined_variables_complete_after_percent()
    {
        var items = Assistance().Complete("#show %le", 9, ScriptLanguage.ZScript)!.Items;
        Assert.Contains(items, i => i is { Text: "%len", Kind: CompletionKind.Function, Signature: "%len(s)" });
        Assert.Contains(items, i => i.Text == "%left");
        var predefined = Assistance().Complete("#say %selw", 10, ScriptLanguage.ZScript)!.Items;
        Assert.Contains(predefined, i => i is { Text: "%selword", Kind: CompletionKind.Predefined });
        Assert.Null(Assistance().Complete("#say %1", 7, ScriptLanguage.ZScript)); // a parameter, not a name
    }

    [Fact]
    public void Variables_complete_with_their_values_and_locals_from_the_script()
    {
        var items = Assistance().Complete("#say @h", 7, ScriptLanguage.ZScript)!.Items;
        Assert.Equal(["@hp", "@hpmax"], items.Select(i => i.Text));
        Assert.Equal("= 100", items[0].Description);
        Assert.Contains(Assistance().Complete("kill @ta", 8, ScriptLanguage.ZScript)!.Items, i => i.Text == "@target"); // in a class
        var locals = Assistance().Complete("#local $target $total\nkill $t", 29, ScriptLanguage.ZScript)!.Items;
        Assert.Equal(["$target", "$total"], locals.Select(i => i.Text));
    }

    [Fact]
    public void Nothing_completes_in_strings_or_comments_or_without_a_letter()
    {
        var a = Assistance();
        Assert.Null(a.Complete("#say \"#al", 9, ScriptLanguage.ZScript));
        Assert.Null(a.Complete("// #al", 6, ScriptLanguage.ZScript));
        Assert.Null(a.Complete("#", 1, ScriptLanguage.ZScript));
        Assert.NotNull(a.Complete("#", 1, ScriptLanguage.ZScript, explicitRequest: true)); // Ctrl+Space lists them all
        Assert.Null(a.Complete("mail@ho", 7, ScriptLanguage.ZScript)?.Items.FirstOrDefault(i => i.Kind == CompletionKind.Command));
        Assert.Null(a.Complete("abc#de", 6, ScriptLanguage.ZScript)); // # inside a word is not a command
    }

    [Fact]
    public void Lua_completes_the_zs_api()
    {
        var a = Assistance();
        var cmd = a.Complete("zs.cmd.al", 9, ScriptLanguage.Lua)!;
        Assert.Contains(cmd.Items, i => i.Text == "alias");
        Assert.Equal((7, 2), (cmd.Start, cmd.Length));
        Assert.Contains(a.Complete("zs.func.le", 10, ScriptLanguage.Lua)!.Items, i => i.Text == "len");
        Assert.Contains(a.Complete("zs.", 3, ScriptLanguage.Lua)!.Items, i => i.Text == "cmd");
        Assert.Contains(a.Complete("loc", 3, ScriptLanguage.Lua)!.Items, i => i.Text == "local");
        Assert.Null(a.Complete("print('zs.cmd.al", 16, ScriptLanguage.Lua));
    }

    // ------------------------------------------------------------------ hints and F1

    [Fact]
    public void The_hint_is_the_command_or_function_the_caret_is_in()
    {
        var a = Assistance();
        var alias = a.SignatureAt("#alias foo {kill $t}", 11, ScriptLanguage.ZScript)!;
        Assert.Equal("#ALIAS", alias.Name);
        Assert.Equal(1, alias.Argument);
        Assert.StartsWith("#AL [aliasname {commands} classname]", alias.Text, StringComparison.Ordinal);
        Assert.Contains("argument 2: CommandStore", alias.Text, StringComparison.Ordinal);
        var left = a.SignatureAt("#show %left(@name, 3)", 19, ScriptLanguage.ZScript)!;
        Assert.Equal(("%left", 1), (left.Name, left.Argument));
        // Inside a nested block the statement there counts; plain text has none.
        Assert.Equal("#SAY", a.SignatureAt("#if (1) {#say hi}", 15, ScriptLanguage.ZScript)!.Name);
        Assert.Null(a.SignatureAt("kill orc", 4, ScriptLanguage.ZScript));
        Assert.Equal("zs.func.left", a.SignatureAt("x = zs.func.left(s, ", 20, ScriptLanguage.Lua)!.Name);
    }

    [Fact]
    public void The_hint_works_with_the_caret_on_a_function_name_too()
    {
        var a = Assistance();
        // In the name, or right after it, with or without the parentheses: the function, no argument marked.
        var inName = a.SignatureAt("#show %left(@name, 3)", 8, ScriptLanguage.ZScript)!;
        Assert.Equal(("%left", -1), (inName.Name, inName.Argument));
        Assert.Equal("%roomkey", a.SignatureAt("#raiseevent onMove {%roomkey}", 25, ScriptLanguage.ZScript)!.Name);
        Assert.Equal("%roomkey", a.SignatureAt("#raiseevent onMove {%roomkey}", 28, ScriptLanguage.ZScript)!.Name);
        // Not in a string or comment.
        Assert.NotEqual("%left", a.SignatureAt("#show \"%left\"", 9, ScriptLanguage.ZScript)?.Name);
    }

    [Fact]
    public void The_hint_shows_the_users_own_functions_in_the_name_and_in_the_arguments()
    {
        var profile = new Profile();
        var fn = new FunctionSetting { Name = "ansiHighlight", Script = "// Text in a colour, then the default colour\n#return %ansi($c)$t%ansi(7)" };
        fn.Parameters.AddRange(["$t", "$c"]);
        profile.Root.Add(fn);
        var a = new ScriptAssistance(() => profile);
        var inName = a.SignatureAt("#say @ansiHighlight(\"x\", 11)", 9, ScriptLanguage.ZScript)!;
        Assert.Equal(("@ansiHighlight", -1), (inName.Name, inName.Argument));
        Assert.Equal("@ansiHighlight($t, $c)", inName.Syntax);
        Assert.Equal("Text in a colour, then the default colour", inName.Summary);
        var inArgs = a.SignatureAt("#say @ansiHighlight(\"x\", 11)", 26, ScriptLanguage.ZScript)!;
        Assert.Equal(("@ansiHighlight", 1), (inArgs.Name, inArgs.Argument));
        Assert.Contains("argument 2: $c", inArgs.Text, StringComparison.Ordinal);
        Assert.NotEqual("@ansiHighlight", a.SignatureAt("#say @nosuch(1)", 7, ScriptLanguage.ZScript)?.Name); // a variable, not a function
        fn.Comment = "Highlights text in a colour"; // the Notes field comes first
        Assert.Equal("Highlights text in a colour", a.SignatureAt("#say @ansiHighlight(\"x\", 11)", 9, ScriptLanguage.ZScript)!.Summary);
    }

    [Theory]
    [InlineData("#al foo", 2, "#al")]
    [InlineData("#show %len(@x)", 9, "%len")]
    [InlineData("#show %len(@x)", 12, "%len")]
    [InlineData("#alias foo {kill orc}", 8, "#ALIAS")]
    [InlineData("#alias foo {kill orc}", 18, "orc")]
    [InlineData("kill orc", 6, "orc")]
    [InlineData("", 0, null)]
    public void F1_finds_the_command_or_function_at_the_caret(string text, int caret, string? topic) =>
        Assert.Equal(topic, ScriptAssistance.HelpTopicAt(text, caret));

    [Fact]
    public void F1_in_Lua_maps_the_zs_api_to_the_reference() =>
        Assert.Equal("#alias", ScriptAssistance.HelpTopicAt("zs.cmd.alias('x', 'y')", 9, ScriptLanguage.Lua));

    // ------------------------------------------------------------------ folding and braces

    [Fact]
    public void Multi_line_brace_blocks_fold_and_braces_in_strings_do_not()
    {
        var text = "#if (@hp < 50) {\n  flee\n  #say \"{not a block\"\n} {\n  kill\n}\n#say {one line}";
        var blocks = ScriptText.Blocks(text, ScriptLanguage.ZScript);
        Assert.Equal(2, blocks.Count);
        Assert.Equal(text.IndexOf('{'), blocks[0].Start);
        Assert.Equal('}', text[blocks[0].End - 1]);
        var lua = "function f()\n  if x then\n    y()\n  end\nend\nlocal t = {1,\n 2}";
        var luaBlocks = ScriptText.Blocks(lua, ScriptLanguage.Lua);
        Assert.Equal(3, luaBlocks.Count); // function, if, the table
        Assert.Equal(0, luaBlocks[0].Start);
        Assert.Equal(lua.IndexOf("end\nlocal", StringComparison.Ordinal) + 3, luaBlocks[0].End);
    }

    [Fact]
    public void The_brace_at_the_caret_is_matched()
    {
        const string text = "#if (%len(@x) > 2) {#say \"}\"} {no}";
        var open = text.IndexOf('{');
        Assert.Equal((open, text.LastIndexOf("} {", StringComparison.Ordinal)), ScriptText.MatchBrace(text, open + 1, ScriptLanguage.ZScript)!.Value);
        Assert.Equal((4, text.IndexOf(") {", StringComparison.Ordinal)), ScriptText.MatchBrace(text, 4, ScriptLanguage.ZScript)!.Value);
        var unbalanced = ScriptText.MatchBrace("#say {oops", 6, ScriptLanguage.ZScript)!.Value;
        Assert.Null(unbalanced.Partner);
        Assert.Null(ScriptText.MatchBrace("kill orc", 3, ScriptLanguage.ZScript));
    }

    // ------------------------------------------------------------------ the editor

    private static (Window Window, ScriptEditor Editor) EditorWindow(ScriptAssistance assistance, string text = "")
    {
        var editor = new ScriptEditor { Text = text, Language = ScriptLanguage.ZScript };
        var window = new Window { Width = 760, Height = 360, Content = editor };
        ScriptEditor.SetAssistance(window, assistance);
        window.Show();
        Ui.Drain();
        editor.Editor.TextArea.Focus();
        editor.Editor.TextArea.Caret.Offset = text.Length;
        Ui.Drain();
        return (window, editor);
    }

    [AvaloniaFact]
    public void Typing_a_command_opens_the_completion_list_and_Enter_accepts_it()
    {
        using var errors = new BindingErrors();
        var (window, editor) = EditorWindow(Assistance());
        window.KeyTextInput("#");
        window.KeyTextInput("a");
        window.KeyTextInput("l");
        Ui.Drain();
        var popup = editor.CompletionPopup;
        Assert.NotNull(popup);
        Assert.Contains(popup!.CompletionList.CompletionData, d => d.Text == "#alias");
        UiShots.Save(window, "editor-completion.png");
        popup.CompletionList.SelectItem("#alias");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("#alias", editor.Text);
        Assert.Null(editor.CompletionPopup);
        window.KeyTextInput(" foo ");
        Ui.Drain();
        Assert.StartsWith("#AL [aliasname {commands} classname]", editor.HintText, StringComparison.Ordinal);
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public void Ctrl_Space_completes_variables_anywhere()
    {
        var (window, editor) = EditorWindow(Assistance(), "#say @");
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.Control);
        Ui.Drain();
        Assert.Equal(["@hp", "@hpmax", "@target"], editor.CompletionPopup!.CompletionList.CompletionData.Select(d => d.Text));
        window.Close();
    }

    [AvaloniaFact]
    public void Blocks_fold_braces_match_and_F1_opens_the_reference()
    {
        string? helpTopic = null;
        const string text = "#if (@hp < 50) {\n  flee\n} {\n  #wait 500\n}";
        var (window, editor) = EditorWindow(Assistance(help: t => helpTopic = t), text);
        editor.RefreshFoldings();
        Assert.Equal(2, editor.Foldings.Count);
        // The indentation guides: under the #if, beside each block's statements.
        Assert.True(editor.IndentGuidesShown);
        Assert.Equal([[], [0], [], [0], []], editor.IndentGuides);
        editor.Editor.TextArea.Caret.Offset = text.IndexOf('{') + 1;
        Ui.Drain();
        Assert.Equal((text.IndexOf('{'), (int?)text.IndexOf("} {", StringComparison.Ordinal)), editor.BraceMatch!.Value);
        editor.Editor.TextArea.Caret.Offset = text.IndexOf("wait", StringComparison.Ordinal) + 2;
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("#wait", helpTopic);
        window.Close();
    }

    [Theory]
    [InlineData("a\n  b\n    c\n  d\ne", "|0|0,2|0|")]
    [InlineData("#if (@a) {\n  one\n\n  two\n  }", "|0|0|0|0")]
    [InlineData("#loop 3 {\n\t#say %i\n}", "|0|")]
    [InlineData("  a\n    b\nc", "|2|")]
    public void Indentation_guides_follow_the_enclosing_lines(string text, string expected) =>
        Assert.Equal(expected, string.Join("|", AzMud.App.Scripting.ScriptText.IndentGuides(text).Select(g => string.Join(",", g))));

    [AvaloniaFact]
    public void The_package_editor_gives_its_script_editors_the_help_and_F1_opens_the_reference_window()
    {
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), windows);
        var profile = ProfileWithVariables();
        profile.Root.Add(new Alias { Name = "heal", Script = "#if (@hp < 50) {cast heal}" });
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { }, new SettingsEditorOptions { ShowHelp = t => vm.ShowHelp(t) });
        editor.Selected = editor.AllNodes().OfType<AliasNodeViewModel>().Single();
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1100, Height = 700 };
        window.Show();
        Ui.Drain();
        var script = window.GetVisualDescendants().OfType<ScriptEditor>().First(e => e.IsEffectivelyVisible && !e.IsReadOnly);
        Assert.Same(editor.Assistance, ScriptEditor.GetAssistance(script));
        script.FocusAt(2);
        window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
        Ui.Drain();
        var help = Assert.Single(windows.HelpShown);
        Assert.Equal("#IF", help.SelectedTopic?.Title);
        // Typing a variable in the alias offers the session's variables.
        script.FocusAt(script.Text!.Length);
        window.KeyTextInput(" @h");
        Ui.Drain();
        Assert.Contains(script.CompletionPopup!.CompletionList.CompletionData, d => d.Text == "@hpmax");
        UiShots.Save(window, "editor-completion-package-editor.png");
        window.Close();
    }

    [AvaloniaFact]
    public void Editor_colours_come_from_the_stx_preferences()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), new FakeWindowService());
        var builtIn = ScriptHighlighting.ColorOf(ScriptLanguage.ZScript, "Comment");
        try
        {
            vm.Prefs.Set("stxComment", null, "#FF0000");
            vm.Prefs.Set("stxCommand", null, "#00FF00");
            vm.Prefs.Set("stxBackground", null, "#101820");
            Assert.Equal(Avalonia.Media.Color.FromRgb(255, 0, 0), ScriptHighlighting.ColorOf(ScriptLanguage.ZScript, "Comment"));
            Assert.Equal(Avalonia.Media.Color.FromRgb(0, 255, 0), ScriptHighlighting.ColorOf(ScriptLanguage.ZScript, "Command"));
            Assert.Equal(Avalonia.Media.Color.FromRgb(0, 255, 0), ScriptHighlighting.ColorOf(ScriptLanguage.Lua, "Keyword"));
            Assert.NotNull(ScriptHighlighting.Background);
            var (window, editor) = EditorWindow(Assistance(), "// red comment\n#say green command");
            Assert.Equal(ScriptHighlighting.Background, editor.Editor.Background);
            window.Close();
            Assert.Equal("#FF0000", vm.Prefs.Get("stxComment", null));
        }
        finally
        {
            foreach (var id in ScriptHighlighting.PreferenceIds) vm.Prefs.Set(id, null, null);
        }
        Assert.Equal(builtIn, ScriptHighlighting.ColorOf(ScriptLanguage.ZScript, "Comment"));
        Assert.Null(ScriptHighlighting.Background);
    }
}

/// <summary>Screenshots for the change's review: written to <c>$AZMUD_UI_SHOTS</c> when it is set.</summary>
internal static class UiShots
{
    public static void Save(TopLevel window, string name)
    {
        if (Environment.GetEnvironmentVariable("AZMUD_UI_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, name), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
    }
}
