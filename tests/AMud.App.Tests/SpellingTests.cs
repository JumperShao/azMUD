using AMud.App.Controls;
using AMud.App.Spelling;
using AMud.App.Tests.Support;
using AMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;

namespace AMud.App.Tests;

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
