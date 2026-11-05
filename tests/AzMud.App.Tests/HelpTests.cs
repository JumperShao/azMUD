using System.Text.RegularExpressions;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>The help window: the user guide beside the reference, links between topics, and Back and Forward.</summary>
public class HelpTests
{
    [Fact]
    public void The_user_guide_is_in_the_help_and_its_links_all_lead_somewhere()
    {
        var library = HelpLibrary.Default;
        var guide = library.Topics.Where(t => t.Book == HelpLibrary.GuideBook).Select(t => t.Title).ToList();
        foreach (var title in new[] { "Welcome to azMUD", "Getting started", "Importing from cMUD and zMUD", "The mapper", "Differences from cMUD" })
            Assert.Contains(title, guide);
        Assert.Equal(HelpLibrary.GuideBook, library.FindExact("getting started")!.Book);
        Assert.Equal("#ALIAS", library.FindExact("#al")!.Title); // commands as cMUD finds them
        Assert.Equal("%len", library.FindExact("%len")!.Title);
        Assert.Null(library.FindExact("no such topic at all"));
        Assert.NotNull(library.Find("speedwalking")); // Find also searches the text

        // Every [text](topic) and `#command` / `%function` the guide names has a topic.
        foreach (var topic in library.Topics.Where(t => t.Book == HelpLibrary.GuideBook))
        {
            foreach (Match link in Regex.Matches(topic.Body, @"\[([^\]]+)\]\(([^)]+)\)"))
                Assert.True(library.FindExact(link.Groups[2].Value) is not null, $"{topic.Title}: link to “{link.Groups[2].Value}”");
            foreach (Match code in Regex.Matches(topic.Body, @"`([#%][A-Za-z]\w*)`"))
                if (code.Groups[1].Value is not ("#commands" or "%functions"))
                    Assert.True(library.FindExact(code.Groups[1].Value) is not null, $"{topic.Title}: {code.Groups[1].Value}");
        }
    }

    [Fact]
    public void Links_Back_and_Forward_go_through_the_topics_read()
    {
        var help = new HelpViewModel(HelpLibrary.Default, _ => { });
        Assert.Equal("Welcome to azMUD", help.SelectedTopic!.Title); // Help › Contents
        Assert.Equal("azMUD user guide", help.BookText);
        Assert.False(help.CanGoBack);

        Assert.True(help.FollowLink("Getting started"));
        Assert.True(help.FollowLink("#ALIAS"));
        Assert.Equal("zScript reference › Commands", help.BookText);
        Assert.False(help.FollowLink("not a topic"));
        Assert.Equal("#ALIAS", help.SelectedTopic!.Title);

        help.GoBackCommand.Execute(null);
        Assert.Equal("Getting started", help.SelectedTopic!.Title);
        help.GoBackCommand.Execute(null);
        Assert.Equal("Welcome to azMUD", help.SelectedTopic!.Title);
        Assert.False(help.GoBackCommand.CanExecute(null));
        help.GoForwardCommand.Execute(null);
        Assert.Equal("Getting started", help.SelectedTopic!.Title);
        Assert.True(help.CanGoForward);

        // A new topic from the middle drops the ones after it, as a browser does.
        help.Show("#VAR");
        Assert.False(help.CanGoForward);
        Assert.Equal(["Welcome to azMUD", "Getting started", "#VARIABLE"], help.History.Select(t => t.Title));

        // A link to a topic the search hides clears the search; searching does not add steps.
        help.SearchText = "Min. abbreviation"; // reference topics only
        var steps = help.History.Count;
        help.FollowLink("Welcome to azMUD");
        Assert.Equal("", help.SearchText);
        Assert.Equal(steps + 1, help.History.Count);
        help.GoBackCommand.Execute(null);
        Assert.Equal("#VARIABLE", help.SelectedTopic!.Title);
    }

    [AvaloniaFact]
    public void The_window_shows_links_and_a_click_on_one_opens_its_topic()
    {
        var help = new HelpViewModel(HelpLibrary.Default, _ => { });
        using var errors = new BindingErrors();
        var window = new HelpWindow { DataContext = help, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        Assert.Contains(window.Links, l => l.Target == "Getting started");
        var link = window.GetVisualDescendants().OfType<TextBlock>()
            .First(t => t.Classes.Contains("helpLink") && (string?)t.Tag == "Getting started");
        var at = link.TranslatePoint(new Point(4, link.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
        Assert.Equal("Getting started", help.SelectedTopic!.Title);

        // A command's topic links the other commands and functions it names; Back is a button and a key.
        help.Show("#ALIAS");
        Ui.Drain();
        Assert.Contains(window.Links, l => l.Target[0] is '#' or '%' && l.Target != "#ALIAS");
        Assert.True(window.FindControl<Avalonia.Controls.Button>("BackButton")!.IsEffectivelyEnabled);
        window.KeyPress(OperatingSystem.IsMacOS() ? Key.OemOpenBrackets : Key.Left,
            OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Alt, PhysicalKey.None, null);
        Ui.Drain();
        Assert.Equal("Getting started", help.SelectedTopic!.Title);
        window.Close();
        Assert.True(errors.Errors.Count == 0, string.Join("\n", errors.Errors));
    }
}
