using AzMud.App.Controls;
using AzMud.App.Preferences;
using AzMud.App.Spelling;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Spell checking: Hunspell with the bundled dictionary, macOS's checker, cMUD's command-line rules and the editor.</summary>
public class SpellingTests
{
    private static readonly Lazy<HunspellSpellChecker> Hunspell = new(() => HunspellSpellChecker.CreateDefault());

    /// <summary>A checker that knows a few words (the rules are tested without a dictionary).</summary>
    private sealed class Words(params string[] words) : ISpellChecker
    {
        private readonly HashSet<string> _words = new(words, StringComparer.OrdinalIgnoreCase);
        public string Name => "test";
        public bool Check(string word) => _words.Contains(word);
        public IReadOnlyList<string> Suggest(string word) => _words.Where(w => w[0] == char.ToLowerInvariant(word[0])).ToList();
        public void Learn(string word) => _words.Add(word);
        public void Ignore(string word) => _words.Add(word);
    }

    [Fact]
    public void The_bundled_dictionary_checks_and_suggests()
    {
        var h = Hunspell.Value;
        Assert.True(h.Check("hello"));
        Assert.True(h.Check("Dragons"));
        Assert.False(h.Check("helo"));
        Assert.Contains("hello", h.Suggest("helo"));
        h.Ignore("Aardwolf");
        Assert.True(h.Check("Aardwolf"));
    }

    [Fact]
    public void The_personal_word_list_is_kept()
    {
        using var dir = new TempDir();
        var file = dir.File("dictionary.txt");
        var h = new HunspellSpellChecker(WeCantSpell.Hunspell.WordList.CreateFromWords(["hello"]), file);
        Assert.False(h.Check("Zugg"));
        h.Learn("Zugg");
        Assert.True(new HunspellSpellChecker(WeCantSpell.Hunspell.WordList.CreateFromWords(["hello"]), file).Check("Zugg"));
    }

    [Fact]
    public void The_macOS_checker_works_where_there_is_one()
    {
        if (!OperatingSystem.IsMacOS() || MacSpellChecker.TryCreate() is not { } mac) return;
        Assert.True(mac.Check("hello"));
        Assert.False(mac.Check("helloqqzz"));
        Assert.NotNull(mac.Suggest("helo"));
    }

    [Fact]
    public void Script_syntax_is_skipped_and_words_are_checked()
    {
        var spelling = new CommandLineSpelling(new Words("tell", "bob", "the", "dragon", "is", "near", "don't"));
        var marked = spelling.Check("tell bob teh dragn is near;#echo @hp %len(x) $local .3n2e http://x.org/a don't 42");
        Assert.Equal(["teh", "dragn"], marked.Select(m => m.Word));
        Assert.Equal("tell bob teh".IndexOf("teh", StringComparison.Ordinal), marked[0].Start);
        spelling.IgnoreFirst = true;
        Assert.Empty(spelling.Check("xyzzy is near"));
        spelling.Enabled = false;
        Assert.Empty(spelling.Check("teh"));
    }

    [Fact]
    public void Commands_functions_variables_and_aliases_are_checked_when_asked()
    {
        var profile = new Profile();
        profile.Root.Add(new Variable { Name = "hp", Value = "10" });
        profile.Root.Add(new Alias { Name = "kk", Script = "kill kobold" });
        var spelling = new CommandLineSpelling(new Words("kill"))
        {
            ProfileSource = () => profile, CheckCommands = true, CheckFunctions = true, CheckVariables = true, CheckAliases = true,
        };
        var marked = spelling.Check("kk;#ech @hp;#al x;#nosuchcmd;#say %len(a) %nosuchfn(b) @mp");
        Assert.Equal(["#nosuchcmd", "%nosuchfn", "@mp"], marked.Select(m => m.Word));
        Assert.All(marked, m => Assert.True(m.IsName));
        Assert.Empty(spelling.Suggest(marked[0]));
    }

    [AvaloniaFact]
    public void The_command_line_underlines_misspelled_words_and_replaces_them_with_a_suggestion()
    {
        var box = new CommandTextBox { Spelling = new CommandLineSpelling(new Words("say", "hello", "world")) };
        var window = new Window { Content = box, Width = 400, Height = 80 };
        window.Show();
        box.Text = "say helo world";
        box.Recheck();
        var word = Assert.Single(box.Misspellings);
        Assert.Equal(("helo", 4), (word.Word, word.Start));
        box.Replace(word, "hello");
        Assert.Equal("say hello world", box.Text);
        box.Recheck();
        Assert.Empty(box.Misspellings);
        box.PasswordChar = '•'; // passwords are never checked
        box.Text = "zzzz";
        box.Recheck();
        Assert.Empty(box.Misspellings);
        window.Close();
    }

    [Fact]
    public void The_auto_correct_list_parses_and_keeps_the_case_of_what_was_typed()
    {
        var list = AutoCorrectList.Parse("teh=the\n// a comment\n\ndont → don't\nnot a typo=x\nbad");
        Assert.Equal(2, list.Count);
        Assert.Equal("the", AutoCorrectList.Find(list, "teh"));
        Assert.Equal("The", AutoCorrectList.Find(list, "Teh"));
        Assert.Equal("THE", AutoCorrectList.Find(list, "TEH"));
        Assert.Equal("don't", AutoCorrectList.Find(list, "dont"));
        Assert.Null(AutoCorrectList.Find(list, "the"));
        // The default list has no MUD commands (i, id…) and every line parses.
        var defaults = AutoCorrectList.Parse(AutoCorrectList.DefaultText);
        Assert.Equal(AutoCorrectList.DefaultText.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length, defaults.Count);
        Assert.DoesNotContain("i", defaults.Keys);
        Assert.Equal("the", defaults["teh"]);
    }

    [Fact]
    public void Auto_correct_replaces_listed_words_but_not_script_syntax()
    {
        var spelling = new CommandLineSpelling(new Words()) { AutoCorrect = true, AutoCorrections = AutoCorrectList.Parse("teh=the\nadn=and") };
        Assert.Equal(("say the", 0), spelling.Correct("say teh", 7));
        Assert.Equal(("say the cat", 0), spelling.Correct("say teh cat", 7));
        Assert.Equal(("say cats and", 0), spelling.Correct("say cats adn", 12));
        Assert.Equal(("say The,", 0), spelling.Correct("say Teh,", 7)); // before the comma that was typed
        Assert.Null(spelling.Correct("say tehx", 8));
        Assert.Null(spelling.Correct("#teh", 4)); // a #command
        Assert.Null(spelling.Correct("say @teh", 8)); // a variable
        Assert.Null(spelling.Correct("say teh2", 8));
        Assert.Equal("the", spelling.Correct("teh", 3)!.Value.Text); // the first word too
        spelling.IgnoreFirst = true;
        Assert.Null(spelling.Correct("teh", 3));
        Assert.Equal("n;say the", spelling.Correct("n;say teh", 9)!.Value.Text);
        spelling.AutoCorrect = false; // cMUD's default
        Assert.Null(spelling.Correct("say teh", 7));
        var longer = new CommandLineSpelling(new Words()) { AutoCorrect = true, AutoCorrections = AutoCorrectList.Parse("dont=don't") };
        Assert.Equal(("say don't", 1), longer.Correct("say dont", 8));
    }

    [AvaloniaFact]
    public void The_command_line_auto_corrects_as_words_are_typed_and_at_enter()
    {
        var controller = new RecordingController();
        var spelling = new CommandLineSpelling(new Words("say", "the", "cat")) { AutoCorrect = true, AutoCorrections = AutoCorrectList.Parse("teh=the\ndont=don't") };
        var box = new CommandTextBox { Spelling = spelling, Controller = controller };
        var window = new Window { Content = box, Width = 400, Height = 80 };
        window.Show();
        box.Focus();
        window.KeyTextInput("say teh ");
        Assert.Equal("say the ", box.Text);
        Assert.Equal(8, box.CaretIndex);
        window.KeyTextInput("cat dont");
        Assert.Equal("say the cat dont", box.Text); // no space yet
        window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
        Assert.Equal(["say the cat don't"], controller.Submitted);
        // A password is never corrected.
        box.Text = "";
        box.PasswordChar = '•';
        window.KeyTextInput("teh ");
        Assert.Equal("teh ", box.Text);
        window.Close();
    }

    /// <summary>A command-line controller that records what is submitted.</summary>
    private sealed class RecordingController : AzMud.App.Input.ICommandLineController
    {
        public List<string> Submitted { get; } = [];
        public AzMud.App.Input.SubmitResult Submit(string text)
        {
            Submitted.Add(text);
            return new AzMud.App.Input.SubmitResult("", false);
        }
        public string? NavigateHistory(string current, bool older) => null;
        public string? SearchHistory(string current, bool older) => null;
        public AzMud.App.Input.CommandLineEdit? Complete(string text, int caret, bool outputOnly) => null;
        public void TextEdited() { }
    }

    [AvaloniaFact]
    public void The_session_follows_the_spelling_preferences()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        using var _ = vm;
        var tab = vm.Active;
        Assert.NotNull(tab.CommandLineSpelling); // cMUD: on by default
        vm.Prefs.Set("IgnoreFirst", null, "1");
        vm.Prefs.Set("SpellVars", null, "1");
        Assert.True(tab.CommandLineSpelling!.IgnoreFirst);
        Assert.True(tab.CommandLineSpelling.CheckVariables);
        // Auto Correct: off by default (cMUD), the built-in list until edited, and the menu's additions saved in the list.
        Assert.False(tab.CommandLineSpelling.AutoCorrect);
        Assert.Equal("the", tab.CommandLineSpelling.AutoCorrections["teh"]);
        vm.Prefs.Set("AutoCorrect", null, "1");
        Assert.True(tab.CommandLineSpelling!.AutoCorrect);
        tab.CommandLineSpelling.AddAutoCorrection!("helo", "hello");
        Assert.Contains("helo=hello", vm.Prefs.Get("AutoCorrectList", null).Split('\n'));
        Assert.Equal("hello", tab.CommandLineSpelling!.AutoCorrections["helo"]);
        Assert.Equal("the", tab.CommandLineSpelling.AutoCorrections["teh"]);
        vm.Prefs.Set("AutoCorrectList", null, "dont=don't");
        Assert.Equal(["dont"], tab.CommandLineSpelling!.AutoCorrections.Keys);
        Assert.NotNull(PreferenceCatalog.Default["AutoCorrectList"].Check("not a typo"));
        vm.Prefs.Set("SpellCheck", null, "0");
        Assert.Null(tab.CommandLineSpelling);
        vm.Prefs.Set("SpellCheckEditor", null, "1");
        Assert.True(ScriptSpellingRenderer.Enabled);
        vm.Prefs.Set("SpellCheckEditor", null, "0");
        Assert.False(ScriptSpellingRenderer.Enabled);
    }

    [Fact]
    public void The_editor_checks_quoted_text_and_comments_only()
    {
        var words = new Words("hello", "there", "a", "note", "about", "this");
        const string script = "#if (@hp < 10) {#say \"helo there\"} // a noet about this\n#echo misspeled but a command argument\n/* speling */";
        var marked = ScriptSpellingRenderer.Misspelled(script, words).Select(m => script.Substring(m.Offset, m.Length)).ToList();
        Assert.Equal(["helo", "noet", "speling"], marked);
    }
}
