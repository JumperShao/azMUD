using AzMud.App.Input;
using Avalonia.Input;

namespace AzMud.App.Tests;

public class CommandHistoryTests
{
    [Fact]
    public void UpDown_WalkHistory_AndRestoreTheDraft()
    {
        var h = new CommandHistory();
        h.Add("north");
        h.Add("look");
        h.Add("say hi");
        Assert.Equal("say hi", h.Previous("dra"));
        Assert.Equal("look", h.Previous("ignored"));
        Assert.Equal("north", h.Previous(""));
        Assert.Null(h.Previous(""));   // nothing older
        Assert.Equal("look", h.Next());
        Assert.Equal("say hi", h.Next());
        Assert.Equal("dra", h.Next()); // draft restored past the newest
        Assert.Null(h.Next());         // not navigating any more
    }

    [Fact]
    public void Commands_shorter_than_the_minimum_length_are_not_saved()
    {
        var h = new CommandHistory { MinLength = 2 };
        h.Add("n");
        h.Add("ne");
        h.Add("look");
        Assert.Equal(["ne", "look"], h.Items);
        h.MinLength = 0;
        h.Add("s");
        Assert.Equal("s", h.Items[^1]);
    }

    [Fact]
    public void Duplicates_MoveToTheEnd_BlankIgnored_CapacityTrims()
    {
        var h = new CommandHistory(capacity: 3);
        h.Add("a");
        h.Add("b");
        h.Add("a");
        h.Add("   ");
        Assert.Equal(["b", "a"], h.Items);
        h.Add("c");
        h.Add("d");
        Assert.Equal(["a", "c", "d"], h.Items);
    }

    [Fact]
    public void PrefixSearch_FindsMatchingEntries()
    {
        var h = new CommandHistory();
        foreach (var c in new[] { "cast fireball", "look", "cast heal", "kill orc" }) h.Add(c);
        Assert.Equal("cast heal", h.SearchPrevious("cast"));
        Assert.Equal("cast fireball", h.SearchPrevious("ignored"));
        Assert.Null(h.SearchPrevious(""));
        Assert.Equal("cast heal", h.SearchNext());
        Assert.Equal("cast", h.SearchNext()); // back to the typed prefix
    }

    [Fact]
    public void Add_ResetsNavigation()
    {
        var h = new CommandHistory();
        h.Add("one");
        h.Previous("");
        h.Add("two");
        Assert.Equal("two", h.Previous(""));
    }
}

public class WordCompletionIndexTests
{
    [Fact]
    public void Complete_ReturnsMostRecentFirst_CaseInsensitive()
    {
        var w = new WordCompletionIndex();
        w.AddText("A goblin warrior attacks the Gandalf.");
        w.AddText("The goblins flee from Galadriel!");
        Assert.Equal(["Galadriel", "Gandalf"], w.Complete("ga"));
        Assert.Equal(["goblins", "goblin"], w.Complete("GOB"));
    }

    [Fact]
    public void ShortWords_Numbers_AndExactMatches_AreSkipped()
    {
        var w = new WordCompletionIndex(minLength: 3);
        w.AddText("an ox 123abc hp100 it's");
        Assert.Empty(w.Complete("a"));
        Assert.Empty(w.Complete("1"));
        Assert.Equal(["hp100"], w.Complete("hp"));
        Assert.Equal(["it's"], w.Complete("it"));
        Assert.Empty(w.Complete("hp100")); // longer words only
        Assert.Empty(w.Complete(""));
    }

    [Fact]
    public void Capacity_PrunesOldestWords()
    {
        var w = new WordCompletionIndex(capacity: 100);
        for (var i = 0; i < 200; i++) w.AddText($"word{i:D3}x");
        Assert.True(w.Count <= 125);
        Assert.Contains("word199x", w.Complete("word1"));
        Assert.DoesNotContain("word000x", w.Complete("word0"));
    }
}

public class KeyNamesTests
{
    [Theory]
    [InlineData(Key.F1, KeyModifiers.None, "F1")]
    [InlineData(Key.A, KeyModifiers.Control, "CTRL-A")]
    [InlineData(Key.F2, KeyModifiers.Alt, "ALT-F2")]
    [InlineData(Key.F5, KeyModifiers.Shift, "SHIFT-F5")]
    [InlineData(Key.X, KeyModifiers.Meta, "META-X")]
    [InlineData(Key.F12, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, "CTRL-ALT-SHIFT-F12")]
    [InlineData(Key.PageUp, KeyModifiers.None, "PGUP")]
    [InlineData(Key.PageDown, KeyModifiers.None, "PGDN")]
    [InlineData(Key.Escape, KeyModifiers.None, "ESC")]
    [InlineData(Key.D7, KeyModifiers.None, "7")]
    [InlineData(Key.NumPad8, KeyModifiers.None, "KEY_PAD8")]
    [InlineData(Key.Add, KeyModifiers.Control, "CTRL-KEY_PAD+")]
    [InlineData(Key.OemMinus, KeyModifiers.None, "-")]
    public void From_MapsKeysToZmudNotation(Key key, KeyModifiers mods, string expected) =>
        Assert.Equal(expected, KeyNames.From(key, mods));

    [Fact]
    public void PhysicalKeypadKeys_WinOverLogicalKeys()
    {
        // With NumLock off the keypad sends arrows; the physical key still says keypad.
        Assert.Equal("KEY_PAD8", KeyNames.From(Key.Up, KeyModifiers.None, PhysicalKey.NumPad8));
        Assert.Equal("KEY_PADENTER", KeyNames.From(Key.Enter, KeyModifiers.None, PhysicalKey.NumPadEnter));
        Assert.Equal("SHIFT-KEY_PAD-", KeyNames.From(Key.Subtract, KeyModifiers.Shift, PhysicalKey.NumPadSubtract));
    }

    [Fact]
    public void ModifierOnlyKeys_AreNotMacroKeys()
    {
        Assert.Null(KeyNames.From(Key.LeftShift, KeyModifiers.Shift));
        Assert.Null(KeyNames.From(Key.LeftCtrl, KeyModifiers.Control));
    }

    [Theory]
    [InlineData(Key.A, true)]
    [InlineData(Key.D5, true)]
    [InlineData(Key.Space, true)]
    [InlineData(Key.Back, true)]
    [InlineData(Key.OemComma, true)]
    [InlineData(Key.F1, false)]
    [InlineData(Key.PageUp, false)]
    [InlineData(Key.LeftShift, false)]
    public void IsEditingKey(Key key, bool expected) => Assert.Equal(expected, KeyNames.IsEditingKey(key));
}
