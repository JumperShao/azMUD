using AzMud.App.ViewModels;
using AzMud.Core.Model;

namespace AzMud.App.Tests;

/// <summary>
/// Tab completion as in cMUD: help, "Tab Completion" (KB 2787) and "Tab completion changes" (KB 2859): "In CMUD, Tab
/// searches the Output Window and the dictionary. Shift+Tab searches only the output window."
/// </summary>
public class TabCompletionTests
{
    private static (CommandInputViewModel Input, Profile Profile) Setup()
    {
        var profile = new Profile();
        var input = new CommandInputViewModel(_ => { }) { ProfileSource = () => profile };
        return (input, profile);
    }

    [Fact]
    public void Tab_uses_the_tab_words_first_then_the_output()
    {
        var (input, profile) = Setup();
        // Help: "#TA zugg ... If you now enter z then press <TAB> the ugg will be filled in for you."
        profile.Root.Add(new TabWord { Name = "zugg" });
        input.Words.AddText("ZuggTheLongName tells you 'hi'");

        var first = input.Complete("z", 1, outputOnly: false);
        Assert.Equal("zugg", first?.Text);
        Assert.Equal(4, first?.Caret);
        // Tab again cycles on to the output's words.
        Assert.Equal("ZuggTheLongName", input.Complete("zugg", 4, outputOnly: false)?.Text);
        Assert.Equal("zugg", input.Complete("ZuggTheLongName", 15, outputOnly: false)?.Text);
    }

    [Fact]
    public void Shift_tab_uses_only_the_output()
    {
        var (input, profile) = Setup();
        // Help: "If you hold down the Shift key when pressing the Tab key, then only the words in the MUD Output window
        // will be used ... your defined Tab Completion words will be ignored."
        profile.Root.Add(new TabWord { Name = "zugg" });
        input.Words.AddText("Zombie ZuggTheLongName");

        Assert.Equal("tell ZuggTheLongName", input.Complete("tell zu", 7, outputOnly: true)?.Text);
        // Shift+Tab again cycles forward through the output words (it does not go backwards).
        Assert.Equal("tell ZuggTheLongName", input.Complete("tell z", 6, outputOnly: true)?.Text);
        Assert.Equal("tell Zombie", input.Complete("tell ZuggTheLongName", 20, outputOnly: true)?.Text);
    }

    [Fact]
    public void A_whole_tab_word_expands_to_its_value()
    {
        var (input, profile) = Setup();
        // Help: "if the Value field for the "Zugg" word was "tell zugg" then when you type "zugg" into the command line and
        // press Tab, it will be expanded into "tell zugg". ... you can enter just 'z', then press Tab to expand it to
        // "zugg" and then press Tab again to expand to the "tell zugg" value."
        profile.Root.Add(new TabWord { Name = "Zugg", Value = "tell zugg" });

        Assert.Equal(new AzMud.App.Input.CommandLineEdit("tell zugg hi", 9), input.Complete("zugg hi", 4, outputOnly: false));
        var word = input.Complete("z", 1, outputOnly: false);
        Assert.Equal("Zugg", word?.Text);
        Assert.Equal("tell zugg", input.Complete(word!.Value.Text, word.Value.Caret, outputOnly: false)?.Text);
        // Shift+Tab ignores the tab words and their values.
        Assert.Null(input.Complete("zugg", 4, outputOnly: true));
    }

    [Fact]
    public void An_alias_name_expands_to_its_script_unless_a_tab_word_has_the_name()
    {
        var (input, profile) = Setup();
        // Help: "If you enter the name of an Alias on the command line and then press Tab, CMUD will replace the command
        // line with the script value of the alias. If there is a tab completion word with the same name as an alias,
        // then the tab completion word will be used instead."
        profile.Root.Add(new Alias { Name = "kk", Script = "kill %1;kick %1" });
        profile.Root.Add(new Alias { Name = "hh", Script = "cast heal" });
        profile.Root.Add(new TabWord { Name = "hh", Value = "hello there" });

        // Only with "Expand Aliases with tab completion" (cMUD's change log: "an option to the User Interface preferences for
        // expanding aliases using tab completion (feature is now OFF by default)").
        Assert.Null(input.Complete("kk", 2, outputOnly: false));
        input.ExpandAliases = true;
        Assert.Equal("kill %1;kick %1", input.Complete("kk", 2, outputOnly: false)?.Text);
        Assert.Equal("hello there", input.Complete("hh", 2, outputOnly: false)?.Text);
        // Only a whole command line is an alias.
        Assert.Null(input.Complete("say kk", 6, outputOnly: false));
    }

    [Fact]
    public void Disabled_tab_words_and_no_profile_fall_back_to_the_output()
    {
        var (input, profile) = Setup();
        var cls = profile.Root.Add(new ClassFolder { Name = "off" });
        cls.Add(new TabWord { Name = "zzhidden" });
        cls.SetEnabledTree(false); // a folder toggle writes the whole subtree; a bare folder.Enabled change does not
        input.Words.AddText("zzvisible");
        Assert.Equal("zzvisible", input.Complete("zz", 2, outputOnly: false)?.Text);

        var bare = new CommandInputViewModel(_ => { });
        bare.Words.AddText("Galadriel");
        Assert.Equal("Galadriel", bare.Complete("ga", 2, outputOnly: false)?.Text);
    }
}
